using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("NyxSound")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace NyxSound
{
    static class ProgramaPrincipal
    {
        [STAThread]
        static int Main(string[] a)
        {
            // --captura carpeta: guarda una imagen de cada página sin abrir ninguna ventana
            if (a.Length == 2 && a[0] == "--captura")
            {
                new Application();
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                new Principal(new Nucleo(a[1])).Capturar(a[1]);
                return 0;
            }
            bool primero;
            using (Mutex m = new Mutex(true, "Local\\NyxSound", out primero))
            using (EventWaitHandle ver = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\NyxSound.Ver"))
            {
                if (!primero) { ver.Set(); return 0; }
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly; // ventana sencilla: ahorra la memoria de la gráfica
                Nucleo n = new Nucleo(null);
                ThreadPool.RegisterWaitForSingleObject(ver, delegate { app.Dispatcher.BeginInvoke(new Action(n.Mostrar)); }, null, -1, false);
                n.Arrancar(a.Length > 0 && a[0] == "--bandeja");
                app.Run();
                return 0;
            }
        }
    }

    class Principal
    {
        static readonly Brush Bien = Pincel("#C9CDDB"), Ambar = Pincel("#E9B872"), Tenue = Pincel("#9DA0AE"), Contorno = Pincel("#5A5C68"), Rojo = Pincel("#FF6A5E");
        static readonly string[] Paginas = { "Sonido", "Micro", "Prueba", "Bateria", "Botones", "Opciones" };
        readonly Window w;
        readonly Nucleo nuc;
        readonly DispatcherTimer rapido, lento, confirmar;
        readonly Onda onda = new Onda();
        DibujoAudifonos dibujo;
        Control salida, cascos, micro;  // salida: lo que mueve el volumen general; cascos: los G435
        bool cargando;                  // los controles se están poniendo al día, no los mueve el usuario
        List<Programa> programas = new List<Programa>();
        string firmaProgramas = "";
        Stopwatch barrido;

        T Q<T>(string n) where T : class { return (T)w.FindName(n); }
        TextBlock Texto(string n) { return Q<TextBlock>(n); }
        static Brush Pincel(string s) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b; }

        public Principal(Nucleo nucleo)
        {
            nuc = nucleo;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ventana.xaml")) w = (Window)XamlReader.Load(s);
            rapido = Nucleo.Reloj(50, delegate { Refrescar(); });
            lento = Nucleo.Reloj(1000, delegate { CadaSegundo(); });
            confirmar = Nucleo.Reloj(6000, delegate { Desconfirmar(); });
            Q<Rectangle>("Grano").Fill = Ornamentos.Grano();
            Q<Image>("Escena").Source = Ornamentos.Escena(w);
            Q<Image>("MarcoPanel").Source = Ornamentos.Marco(w, 600, 690);
            Q<Image>("Filete").Source = Ornamentos.Filete(w, 500);
            dibujo = new DibujoAudifonos(Q<Canvas>("Dibujo"));
            for (int i = 0; i < 10; i++)
            {
                System.Windows.Shapes.Path b = new System.Windows.Shapes.Path();
                b.Data = Geometry.Parse("M 8,0 L 16,10 L 8,20 L 0,10 Z"); b.HorizontalAlignment = HorizontalAlignment.Center;
                Q<UniformGrid>("Barra").Children.Add(b);
            }
            foreach (string n in Paginas) { string p = n; Q<RadioButton>("Nav" + n).Checked += delegate { VerPagina(p); }; }
            CrearSonido();
            CrearMicro();
            CrearPrueba();
            CrearChuleta();
            CrearOpciones();
            Q<Button>("BtnMinimizar").Click += delegate { w.WindowState = WindowState.Minimized; };
            Q<Button>("BtnCerrar").Click += delegate { w.Close(); };
            Q<Button>("BtnLeer").Click += delegate { PedirBateria(); };
            w.Closed += Cerrada;
            w.IsVisibleChanged += delegate { Vigilar(); };
            w.StateChanged += delegate { Vigilar(); };
            nuc.Cambio += MostrarBateria;
            nuc.CambioAparatos += BuscarAparatos;
            BuscarAparatos();
            MostrarBateria();
        }

        public void Mostrar()
        {
            w.Show();
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
        }

        /// <summary>Solo se miran los niveles con la ventana a la vista: en segundo plano la app no hace nada.</summary>
        void Vigilar()
        {
            bool ver = w.IsVisible && w.WindowState != WindowState.Minimized;
            if (ver == rapido.IsEnabled) return;
            if (ver) { rapido.Start(); lento.Start(); CadaSegundo(); } else { rapido.Stop(); lento.Stop(); }
        }

        // ---------- batería ----------

        bool pidiendo;

        void PedirBateria()
        {
            if (nuc.Leyendo || pidiendo) return;
            if (confirmar.IsEnabled) { Desconfirmar(); nuc.Leer(); return; }
            pidiendo = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool uso = Nucleo.SonidoEnUso() != false; // ante la duda, preguntar antes de cortar
                w.Dispatcher.BeginInvoke(new Action(delegate
                {
                    pidiendo = false;
                    if (!uso) { nuc.Leer(); return; }
                    confirmar.Start();
                    Q<Button>("BtnLeer").Content = "Leer igual";
                    Texto("Tiempo").Text = "Estás usando el sonido o el micro. Al leer se cortan un momento, menos de un segundo.";
                }));
            });
        }

        void Desconfirmar() { confirmar.Stop(); MostrarBateria(); }

        void MostrarBateria()
        {
            if (confirmar.IsEnabled) return;
            int bat = nuc.Carga;
            Texto("Conexion").Text = nuc.HayReceptor ? "Receptor conectado" : cascos != null ? "Conectados sin receptor" : "Receptor no conectado";
            Texto("Bateria").Text = bat < 0 ? "–" : bat + " %";
            Button b = Q<Button>("BtnLeer");
            b.Content = nuc.Leyendo ? "Leyendo…" : "Leer batería";
            b.IsEnabled = nuc.HayReceptor && !nuc.Leyendo;
            string a = nuc.Antiguedad;
            Texto("Tiempo").Text = nuc.Leyendo ? "Preguntando a los audífonos" : nuc.Problema != "" ? nuc.Problema
                : !nuc.HayReceptor ? "Enchufa el receptor USB para leer la batería" : bat < 0 ? "Aún sin leer. Al leerla, el sonido se corta menos de un segundo"
                : "Quedan unas " + Historial.Horas(nuc.Historial.Quedan()) + (nuc.Historial.DuracionReal() > 0 ? " de uso" : ", según Logitech") + ". " + char.ToUpper(a[0]) + a.Substring(1);
            UIElementCollection tramos = Q<UniformGrid>("Barra").Children;
            Brush lleno = bat <= Nucleo.Limite ? Rojo : Bien;
            for (int i = 0; i < 10; i++)
            {
                Shape s = (Shape)tramos[i];
                bool si = bat >= 0 && i * 10 < bat;
                s.Fill = si ? lleno : Brushes.Transparent; s.Stroke = si ? lleno : Contorno;
            }
            if (pagina == "Bateria") MostrarHistorial();
            Texto("SolaNota").Text = nuc.Estrenada ? "Cada media hora, y solo si no suena nada y ningún programa usa el micro."
                : "Empezará después de que la leas tú la primera vez con el botón «Leer batería».";
        }

        // ---------- historial ----------

        void MostrarHistorial()
        {
            Historial h = nuc.Historial;
            double real = h.DuracionReal(), quedan = h.Quedan();
            Texto("BatQuedan").Text = quedan < 0 ? "–" : Historial.Horas(quedan);
            Texto("BatDura").Text = real > 0 ? Historial.Horas(real) : "–";
            Texto("BatUsados").Text = h.Puntos.Count == 0 ? "–" : Historial.Horas(h.UsadosAhora());
            string n = h.Puntos.Count == 0 ? "Lee la batería una vez para empezar."
                : real <= 0 ? "Aún aprendiendo: lo que queda se calcula con las 18 horas que promete Logitech. Con un 10 % gastado sabré cuánto duran los tuyos."
                : "Medido con tus audífonos. Logitech promete 18 horas" + (real >= 17 * 60 ? ", y las dan." : ": los tuyos dan un " + Math.Round(real / Historial.SegunLogitech * 100) + " %.");
            if (!Nucleo.IniciaConWindows()) n += " Solo cuento las horas con la app abierta, aunque sea junto al reloj.";
            Texto("BatNota").Text = n;
            Graficar(h.Puntos);
            ListarCargas(h);
        }

        /// <summary>Una sola línea, porcentaje contra tiempo. Al pasar el ratón por cada lectura se ve su detalle.</summary>
        void Graficar(List<Punto> todos)
        {
            const double X = 44, Y = 8, An = 444, Al = 116;
            Canvas c = Q<Canvas>("Grafica");
            c.Children.Clear();
            DateTime fin = DateTime.UtcNow, ini = fin.AddDays(-7);
            if (todos.Count > 0 && todos[0].Cuando > ini) ini = todos[0].Cuando;
            if ((fin - ini).TotalHours < 24) ini = fin.AddHours(-24);
            double total = (fin - ini).TotalSeconds;
            bool dias = total > 2.5 * 86400;
            Texto("GrafTitulo").Text = dias ? "Batería, últimos " + Math.Round(total / 86400) + " días" : "Batería, últimas " + Math.Round(total / 3600) + " horas";
            foreach (int p in new int[] { 0, 50, 100 })
            {
                double y = Y + Al * (1 - p / 100.0);
                Raya(c, X, y, X + An, y, p == 0 ? Contorno : Pincel("#33343C"));
                Rotulo(c, p + " %", 0, y - 9, 36, TextAlignment.Right);
            }
            // Marcas de tiempo en horas o días redondos, en la hora de aquí
            double salto = dias ? 24 : total > 86400 * 1.2 ? 12 : 6;
            DateTime m = ini.ToLocalTime().Date;
            for (; m.ToUniversalTime() < fin; m = m.AddHours(salto))
            {
                double x = X + (m.ToUniversalTime() - ini).TotalSeconds / total * An;
                if (x < X + 2) continue;
                Raya(c, x, Y + Al, x, Y + Al + 4, Contorno);
                if (x > X + 14 && x < X + An - 14) Rotulo(c, dias ? m.ToString("ddd d", Es).Replace(".", "") : m.ToString("H:mm"), x - 30, Y + Al + 6, 60, TextAlignment.Center);
            }
            Polyline l = new Polyline();
            l.Stroke = Bien; l.StrokeThickness = 2; l.StrokeLineJoin = PenLineJoin.Round;
            c.Children.Add(l);
            List<Point> pts = new List<Point>(); List<Punto> ver = new List<Punto>();
            foreach (Punto p in todos)
            {
                if (p.Cuando < ini) continue;
                Point q = new Point(X + (p.Cuando - ini).TotalSeconds / total * An, Y + Al * (1 - p.Pc / 100.0));
                l.Points.Add(q); pts.Add(q); ver.Add(p);
            }
            for (int i = 0; i < pts.Count; i++)
            {
                bool ultimo = i == pts.Count - 1;
                // Zona de ratón mayor que la marca; las marcas solo se dibujan si caben
                Ellipse z = new Ellipse(), o = new Ellipse();
                z.Width = z.Height = 20; z.Fill = Brushes.Transparent;
                o.Width = o.Height = 8; o.Fill = Bien; o.Stroke = Pincel("#19191B"); o.StrokeThickness = 1.5; o.IsHitTestVisible = false;
                o.Visibility = ultimo || pts.Count <= 24 ? Visibility.Visible : Visibility.Hidden;
                Visibility antes = o.Visibility;
                z.MouseEnter += delegate { o.Visibility = Visibility.Visible; }; z.MouseLeave += delegate { o.Visibility = antes; };
                z.ToolTip = ver[i].Pc + " %, " + ver[i].Cuando.ToLocalTime().ToString("ddd d MMM, H:mm", Es) + (ver[i].Uso >= 1 ? "\n" + Historial.Horas(ver[i].Uso) + " de uso desde la anterior" : "");
                ToolTipService.SetInitialShowDelay(z, 0);
                Canvas.SetLeft(z, pts[i].X - 10); Canvas.SetTop(z, pts[i].Y - 10); Canvas.SetLeft(o, pts[i].X - 4); Canvas.SetTop(o, pts[i].Y - 4);
                c.Children.Add(o); c.Children.Add(z);
                if (ultimo) Rotulo(c, ver[i].Pc + " %", Math.Min(pts[i].X - 20, X + An - 40), pts[i].Y < Y + 26 ? pts[i].Y + 8 : pts[i].Y - 25, 40, TextAlignment.Center).Foreground = Bien;
            }
        }
        static readonly System.Globalization.CultureInfo Es = new System.Globalization.CultureInfo("es-ES");

        static void Raya(Canvas c, double x1, double y1, double x2, double y2, Brush b)
        {
            Line r = new Line(); r.X1 = x1; r.Y1 = y1; r.X2 = x2; r.Y2 = y2; r.Stroke = b; r.StrokeThickness = 1; r.SnapsToDevicePixels = true;
            c.Children.Add(r);
        }
        static TextBlock Rotulo(Canvas c, string s, double x, double y, double an, TextAlignment al)
        {
            TextBlock t = new TextBlock(); t.Text = s; t.Width = an; t.TextAlignment = al; t.FontSize = 13; t.Foreground = Tenue; t.IsHitTestVisible = false;
            Canvas.SetLeft(t, x); Canvas.SetTop(t, y);
            c.Children.Add(t);
            return t;
        }

        void ListarCargas(Historial h)
        {
            Panel p = Q<StackPanel>("Cargas");
            p.Children.Clear();
            List<Tramo> l = h.Tramos();
            for (int i = l.Count - 1, n = 0; i >= 0 && n < 4; i--, n++)
            {
                Tramo t = l[i];
                bool actual = i == l.Count - 1;
                DateTime a = t.Desde.ToLocalTime(), b = t.Hasta.ToLocalTime();
                double min = t.Min + (actual ? h.Pendiente : 0);
                string[] s = { actual ? "Desde el " + a.ToString("d MMM", Es) : a.Date == b.Date ? a.ToString("d MMM", Es) : a.ToString("d MMM", Es) + " a " + b.ToString("d MMM", Es),
                    t.De == t.A ? "Al " + t.A + " %" : "Del " + t.De + " al " + t.A + " %", Historial.Horas(min) + " de uso", t.Completa > 0 ? "entera: " + Historial.Horas(t.Completa) : "" };
                Grid g = new Grid();
                g.Margin = new Thickness(0, 0, 0, 4);
                double[] an = { 136, 124, 124, 110 };
                for (int k = 0; k < 4; k++)
                {
                    ColumnDefinition d = new ColumnDefinition(); d.Width = new GridLength(an[k]); g.ColumnDefinitions.Add(d);
                    TextBlock x = new TextBlock(); x.Text = s[k].Replace(".", ""); x.FontSize = 14; if (k < 3) x.Foreground = k == 0 ? Bien : Tenue;
                    Grid.SetColumn(x, k); g.Children.Add(x);
                }
                p.Children.Add(g);
            }
        }

        // ---------- aparatos ----------

        void BuscarAparatos()
        {
            Soltar();
            cargando = true;
            try
            {
                List<Aparato> salidas = Sonido.Lista(false), entradas = Sonido.Lista(true);
                string ps = Sonido.Predeterminado(false), pe = Sonido.Predeterminado(true);
                Aparato g = salidas.Find(delegate(Aparato a) { return a.EsG435; }), m = entradas.Find(delegate(Aparato a) { return a.EsG435; });
                Aparato fx = salidas.Find(delegate(Aparato a) { return a.EsFxSound && a.Id == ps; });
                if (g != null) { cascos = new Control(g); salida = fx != null ? new Control(fx) : new Control(g); }
                if (m != null) micro = new Control(m);
                Elegir(Q<WrapPanel>("Salidas"), salidas, ps);
                Elegir(Q<WrapPanel>("Entradas"), entradas, pe);
                Texto("VolumenNota").Text = g == null ? "No encuentro los audífonos en Windows." : fx != null
                    ? "Tu sonido pasa por FxSound antes de llegar a los audífonos; esto mueve ese volumen, el mismo que las teclas."
                    : "Es el volumen de los audífonos en Windows.";
                Aparato act = salidas.Find(delegate(Aparato a) { return a.Id == ps; });
                Texto("SalidaNota").Text = fx != null ? "Si eliges los audífonos, te saltas los efectos de FxSound."
                    : act != null && !act.EsG435 ? "Ahora mismo Windows no suena por los audífonos." : "";
            }
            catch (Exception e) { Debug.WriteLine(e); Soltar(); Texto("VolumenNota").Text = "Windows no deja ver los aparatos de sonido: " + e.Message; }
            finally { cargando = false; }
            foreach (string n in new string[] { "Volumen", "BtnMudo", "BtnIzq", "BtnAmbos", "BtnDer", "BtnBarrido" }) Q<FrameworkElement>(n).IsEnabled = cascos != null;
            foreach (string n in new string[] { "MicroVol", "BtnMicroMudo", "BtnGrabar" }) Q<FrameworkElement>(n).IsEnabled = micro != null;
            LeerVolumenes();
            MostrarBateria();
        }

        void Soltar()
        {
            foreach (Control c in new Control[] { salida, cascos, micro }) if (c != null) c.Dispose();
            salida = cascos = micro = null;
        }

        void Elegir(Panel p, List<Aparato> l, string elegido)
        {
            p.Children.Clear();
            foreach (Aparato a in l)
            {
                Aparato k = a;
                RadioButton r = new RadioButton();
                r.Style = (Style)w.Resources["Op"]; r.GroupName = p.Name;
                r.Content = a.EsG435 ? "Audífonos G435" : a.EsFxSound ? "FxSound" : a.Nombre; r.ToolTip = a.Nombre + " (" + a.Interfaz + ")";
                r.IsChecked = a.Id == elegido;
                r.Checked += delegate
                {
                    if (cargando) return;
                    try { Sonido.PonerPredeterminado(k.Id); }
                    catch (Exception e) { Texto("SalidaNota").Text = "Windows no dejó cambiarlo: " + e.Message; return; }
                    w.Dispatcher.BeginInvoke(new Action(BuscarAparatos));
                };
                p.Children.Add(r);
            }
        }

        /// <summary>Los aparatos pueden desaparecer en cualquier momento: si uno falla, se vuelven a buscar cuando Windows avise.</summary>
        void Con(Control c, Action<Control> hacer)
        {
            if (c == null) return;
            try { hacer(c); }
            catch (Exception e) { Debug.WriteLine(e); Soltar(); }
        }

        void LeerVolumenes()
        {
            cargando = true;
            Con(salida, delegate(Control c) { Q<Slider>("Volumen").Value = Math.Round(c.Volumen * 100); Q<Button>("BtnMudo").Content = c.Mudo ? "Activar" : "Silenciar"; });
            Con(micro, delegate(Control c) { Q<Slider>("MicroVol").Value = Math.Round(c.Volumen * 100); Q<Button>("BtnMicroMudo").Content = c.Mudo ? "Activar" : "Silenciar"; });
            Texto("VolumenTxt").Text = salida == null ? "–" : Q<Slider>("Volumen").Value + " %";
            Texto("MicroVolTxt").Text = micro == null ? "–" : Q<Slider>("MicroVol").Value + " %";
            cargando = false;
        }

        // ---------- sonido ----------

        void CrearSonido()
        {
            Slider v = Q<Slider>("Volumen");
            v.ValueChanged += delegate { if (cargando) return; Con(salida, delegate(Control c) { c.Volumen = (float)(v.Value / 100); }); Texto("VolumenTxt").Text = Math.Round(v.Value) + " %"; };
            Q<Button>("BtnMudo").Click += delegate { Con(salida, delegate(Control c) { c.Mudo = !c.Mudo; }); LeerVolumenes(); };
        }

        void ListarProgramas()
        {
            Panel l = Q<StackPanel>("Programas");
            if (l.IsMouseCaptureWithin) return; // se está arrastrando un volumen
            List<Programa> nuevos;
            try { nuevos = Sonido.Programas(); } catch (Exception e) { Debug.WriteLine(e); return; }
            string firma = Firma(nuevos);
            if (firma == firmaProgramas) { foreach (Programa p in nuevos) p.Soltar(); return; }
            foreach (Programa p in programas) p.Soltar();
            programas = nuevos; firmaProgramas = firma;
            l.Children.Clear();
            foreach (Programa p in programas) l.Children.Add(Fila(p));
            if (programas.Count == 0)
            {
                TextBlock t = new TextBlock();
                t.Style = (Style)w.Resources["Nota"]; t.Text = "Ningún programa está usando el sonido.";
                l.Children.Add(t);
            }
        }

        static string Firma(List<Programa> l)
        {
            string f = "";
            foreach (Programa p in l) f += p.Clave + (p.Mudo ? "-" : "+") + Math.Round(p.Volumen * 100) + "x" + p.Sesiones.Count + "|";
            return f;
        }

        // Lo que cambia el usuario aquí se apunta en la firma, para no rehacer la lista bajo sus manos
        UIElement Fila(Programa p)
        {
            Grid g = new Grid();
            g.Margin = new Thickness(0, 0, 4, 6);
            foreach (double a in new double[] { 150, 0, 62, 112 }) { ColumnDefinition c = new ColumnDefinition(); if (a > 0) c.Width = new GridLength(a); g.ColumnDefinitions.Add(c); }
            TextBlock n = new TextBlock(), v = new TextBlock();
            n.Text = p.Nombre; n.TextTrimming = TextTrimming.CharacterEllipsis; n.VerticalAlignment = v.VerticalAlignment = VerticalAlignment.Center; n.Margin = new Thickness(0, 0, 10, 0);
            v.Text = Math.Round(p.Volumen * 100) + " %"; v.TextAlignment = TextAlignment.Right; v.Margin = new Thickness(0, 0, 14, 0);
            Slider s = new Slider();
            s.Maximum = 100; s.LargeChange = 5; s.IsMoveToPointEnabled = true; s.Value = p.Volumen * 100;
            AutomationProperties.SetName(s, "Volumen de " + p.Nombre);
            s.ValueChanged += delegate { p.PonerVolumen((float)(s.Value / 100)); v.Text = Math.Round(s.Value) + " %"; firmaProgramas = Firma(programas); };
            Button b = new Button();
            b.Content = p.Mudo ? "Activar" : "Silenciar"; b.Padding = new Thickness(8, 5, 8, 5);
            AutomationProperties.SetName(b, (p.Mudo ? "Activar " : "Silenciar ") + p.Nombre);
            b.Click += delegate { p.PonerMudo(!p.Mudo); b.Content = p.Mudo ? "Activar" : "Silenciar"; AutomationProperties.SetName(b, b.Content + " " + p.Nombre); firmaProgramas = Firma(programas); };
            UIElement[] u = { n, s, v, b };
            for (int i = 0; i < 4; i++) { Grid.SetColumn(u[i], i); g.Children.Add(u[i]); }
            return g;
        }

        // ---------- micro ----------

        void CrearMicro()
        {
            Slider v = Q<Slider>("MicroVol");
            v.ValueChanged += delegate { if (cargando) return; Con(micro, delegate(Control c) { c.Volumen = (float)(v.Value / 100); }); Texto("MicroVolTxt").Text = Math.Round(v.Value) + " %"; };
            Q<Button>("BtnMicroMudo").Click += delegate { Con(micro, delegate(Control c) { c.Mudo = !c.Mudo; }); LeerVolumenes(); };
            Q<Button>("BtnGrabar").Click += delegate
            {
                if (onda.Ocupada) { onda.Parar(); return; }
                TextBlock t = Texto("GrabarTxt");
                t.Text = "Habla ahora…"; Q<Button>("BtnGrabar").Content = "Parar";
                onda.Grabar(4, delegate(short[] pcm, string error)
                {
                    AlTerminar(delegate
                    {
                        if (pcm == null) { t.Text = error; Q<Button>("BtnGrabar").Content = "Grabar y oírme"; return; }
                        t.Text = "Así te oyen…";
                        onda.Tocar(pcm, 1, delegate(string e2) { AlTerminar(delegate { t.Text = e2 ?? ""; Q<Button>("BtnGrabar").Content = "Grabar y oírme"; }); });
                    });
                });
            };
        }

        /// <summary>Vuelve a la ventana cuando el hilo de sonido ya ha acabado del todo.</summary>
        void AlTerminar(Action hacer)
        {
            w.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!onda.Ocupada) { hacer(); return; }
                DispatcherTimer t = null;
                t = Nucleo.Reloj(15, delegate { if (onda.Ocupada) return; t.Stop(); hacer(); });
                t.Start();
            }));
        }

        // ---------- prueba ----------

        double VolumenPrueba { get { double v = 1; Con(salida, delegate(Control c) { if (c.Aparato.EsFxSound) v = c.Volumen; }); return v; } }

        void CrearPrueba()
        {
            string[] n = { "BtnIzq", "BtnAmbos", "BtnDer" };
            for (int i = 0; i < 3; i++) { int lado = i - 1; Q<Button>(n[i]).Click += delegate { Tocar(delegate { return Tonos.Toque(lado, VolumenPrueba); }, null); }; }
            Q<Button>("BtnBarrido").Click += delegate
            {
                if (barrido != null) { onda.Parar(); return; }
                Tocar(delegate { barrido = Stopwatch.StartNew(); Q<Button>("BtnBarrido").Content = "Parar"; return Tonos.Barrido(VolumenPrueba); },
                    delegate { barrido = null; Q<Button>("BtnBarrido").Content = "Empezar barrido"; Texto("BarridoTxt").Text = ""; });
            };
        }

        void Tocar(Func<short[]> crear, Action fin)
        {
            if (onda.Ocupada) return;
            bool mudo = false;
            Con(salida, delegate(Control c) { mudo = c.Mudo; });
            Con(cascos, delegate(Control c) { mudo |= c.Mudo; });
            Texto("PruebaTxt").Text = mudo ? "El sonido está silenciado: actívalo en la página Sonido." : "";
            if (mudo) return;
            onda.Tocar(crear(), 2, delegate(string error) { AlTerminar(delegate { Texto("PruebaTxt").Text = error ?? ""; if (fin != null) fin(); }); });
        }

        // ---------- chuleta ----------

        void CrearChuleta()
        {
            // Del manual oficial de Logitech para los G435
            string[,] t = {
                { "Encender", "Botón de encendido, 1,5 s" }, { "Apagar", "Botón de encendido, 3 s. Se apagan solos a los 30 min sin usarlos" },
                { "Ver la batería en su luz", "Botón de encendido, un toque. Verde: más del 30 %. Rojo: del 15 al 30 %. Rojo intermitente: menos del 15 %" },
                { "Silenciar el micro", "Botón de silencio, un toque" },
                { "Oír tu propia voz", "Silencio, dos toques seguidos. Dos destellos naranjas: activado. Uno: desactivado" },
                { "Oír tu voz más o menos", "Silencio y volumen + o –, un toque" },
                { "Proteger el oído, máximo 85 dB", "Silencio y volumen –, 3 s. Luz naranja fija" },
                { "Volver al máximo de 100 dB", "Silencio y volumen +, 3 s. Tres destellos naranjas" },
                { "Pasar de receptor a Bluetooth", "Silencio, 3 s. Azul: Bluetooth. Turquesa: receptor" },
                { "Emparejar por Bluetooth", "Encendido y silencio, 3 s. Destellos azules" } };
            Panel p = Q<StackPanel>("Chuleta");
            for (int i = 0; i < t.GetLength(0); i++)
            {
                DockPanel d = new DockPanel();
                d.Margin = new Thickness(0, 0, 8, 6);
                System.Windows.Shapes.Path e = new System.Windows.Shapes.Path();
                e.Data = Ornamentos.FormaEstrella(new Point(8, 8), 7, 0.24); e.Fill = Bien;
                e.Width = 16; e.Height = 16; e.Margin = new Thickness(0, 2, 12, 0); e.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(e, Dock.Left);
                StackPanel s = new StackPanel();
                TextBlock a = new TextBlock(), b = new TextBlock();
                a.Text = t[i, 0]; b.Text = t[i, 1]; b.Foreground = Tenue; b.FontSize = 13; b.TextWrapping = TextWrapping.Wrap;
                s.Children.Add(a); s.Children.Add(b);
                d.Children.Add(e); d.Children.Add(s);
                p.Children.Add(d);
            }
        }

        // ---------- opciones ----------

        void CrearOpciones()
        {
            string[] claves = { "Sola", "Avisar", "Bandeja" };
            foreach (string n in claves)
            {
                CheckBox c = Q<CheckBox>(n);
                string k = n.ToLowerInvariant();
                c.IsChecked = nuc.Cfg.Num(k, 1) == 1;
                AlMarcar(c, delegate { nuc.Cfg.Poner(k, c.IsChecked == true ? 1 : 0); nuc.Guardar(); });
            }
            CheckBox ini = Q<CheckBox>("Inicio");
            ini.IsChecked = Nucleo.IniciaConWindows();
            AlMarcar(ini, delegate { Nucleo.PonerInicio(ini.IsChecked == true); });

            string[] nombres = { "Plata", "Rojo", "Naranja", "Amarillo", "Verde", "Turquesa", "Azul", "Violeta", "Magenta" };
            string[] hex = { "#C9CDDB", "#FF2A2A", "#FF6A00", "#FFC800", "#22E04A", "#00F0C8", "#2A6BFF", "#7E2AFF", "#E124FF" };
            for (int i = 0; i < hex.Length; i++)
            {
                string h = hex[i];
                Button b = new Button();
                b.Style = (Style)w.Resources["Muestra"]; b.Margin = new Thickness(0, 0, i == hex.Length - 1 ? 0 : 12, 0);
                b.Background = Pincel(h); b.ToolTip = nombres[i]; b.Tag = null;
                AutomationProperties.SetName(b, nombres[i]);
                b.Click += delegate { nuc.Cfg.Poner("color", h); nuc.Guardar(); Tenir(h); };
                Q<WrapPanel>("Muestras").Children.Add(b);
            }
            string mio = nuc.Cfg.Texto("color", "#E124FF");
            Tenir(Array.IndexOf(hex, mio) < 0 ? "#E124FF" : mio);
        }

        /// <summary>No se usa Click: con lectores de pantalla y otras ayudas la casilla cambia sin que haya clic.</summary>
        static void AlMarcar(CheckBox c, Action hacer) { c.Checked += delegate { hacer(); }; c.Unchecked += delegate { hacer(); }; }

        void Tenir(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            w.Resources["Acento"] = Pincel(hex);
            RadialGradientBrush h = new RadialGradientBrush();
            h.MappingMode = BrushMappingMode.Absolute;
            h.GradientOrigin = h.Center = new Point(230, 300); h.RadiusX = 228; h.RadiusY = 250;
            h.GradientStops.Add(new GradientStop(Color.FromArgb(165, c.R, c.G, c.B), 0));
            h.GradientStops.Add(new GradientStop(Color.FromArgb(120, c.R, c.G, c.B), 0.55));
            h.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            w.Resources["Halo"] = h;
            foreach (Button m in Q<WrapPanel>("Muestras").Children) m.Tag = ((SolidColorBrush)m.Background).Color == c ? "si" : null;
        }

        // ---------- ventana ----------

        string pagina = "Sonido";

        void VerPagina(string p)
        {
            pagina = p;
            foreach (string n in Paginas) Q<FrameworkElement>("Pag" + n).Visibility = n == p ? Visibility.Visible : Visibility.Collapsed;
            if (p == "Sonido") ListarProgramas();
            if (p == "Bateria") MostrarHistorial();
        }

        int tic;
        void CadaSegundo()
        {
            tic++;
            if (cascos == null && tic % 3 == 0 && !Mouse()) BuscarAparatos(); // por si Windows no avisó
            if (tic % 5 == 4 && !Mouse()) ComprobarSalida();
            if (!Mouse()) LeerVolumenes(); // por si se cambió con las teclas
            if (pagina == "Sonido") ListarProgramas();
            Con(micro, delegate(Control c)
            {
                bool uso = Sonido.EnUso(c.Aparato.Id);
                Texto("MicroNota").Text = c.Mudo ? "Silenciado en Windows: nadie te oye." : uso
                    ? "Un programa lo está usando. Si hablas y la barra no se mueve, silenciaste con el botón de los audífonos: ese silencio no llega al PC."
                    : "Ningún programa lo está usando, así que la barra está quieta. Grábate para probarlo.";
            });
        }

        static bool Mouse() { return System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed; }

        /// <summary>Por si la salida o el micro se cambiaron desde la barra de tareas.</summary>
        void ComprobarSalida()
        {
            try
            {
                string s = Sonido.Predeterminado(false) + Sonido.Predeterminado(true);
                if (s != predeterminados) { bool primera = predeterminados == null; predeterminados = s; if (!primera) BuscarAparatos(); }
            }
            catch (Exception e) { Debug.WriteLine(e); }
        }
        string predeterminados;

        void Refrescar()
        {
            float i = 0, d = 0, m = 0, x = 0;
            bool mudo = false, microMudo = false;
            Con(cascos, delegate(Control c) { c.Nivel(out i, out d); mudo = c.Mudo; });
            Con(micro, delegate(Control c) { c.Nivel(out m, out x); microMudo = c.Mudo; });
            Pintar(Cuentas.Visible(i), Cuentas.Visible(d), Cuentas.Visible(m), mudo, microMudo);
            if (barrido != null && barrido.IsRunning)
            {
                double f = Tonos.FrecuenciaBarrido(barrido.Elapsed.TotalSeconds);
                Texto("BarridoTxt").Text = f < 1000 ? Math.Round(f / 5) * 5 + " Hz" : (f / 1000).ToString("0.0") + " kHz";
            }
        }

        void Pintar(double i, double d, double m, bool mudo, bool microMudo)
        {
            dibujo.Mover(i, d, m, mudo, microMudo, cascos != null, (Brush)w.Resources["Acento"]);
            Q<FrameworkElement>("Resplandor").Opacity = cascos == null || mudo ? 0.25 : 0.8; // quieto: es casi media ventana y moverlo costaba mucha CPU
            foreach (KeyValuePair<string, double> k in new Dictionary<string, double> { { "NivelIzq", i }, { "NivelDer", d }, { "MicroNivel", m } })
            {
                FrameworkElement r = Q<FrameworkElement>(k.Key);
                double ancho = ((FrameworkElement)r.Parent).ActualWidth - 8;
                r.Width = Math.Max(0, Math.Round(ancho * k.Value));
            }
        }

        void Cerrada(object s, EventArgs e)
        {
            nuc.Cambio -= MostrarBateria; nuc.CambioAparatos -= BuscarAparatos;
            rapido.Stop(); lento.Stop(); confirmar.Stop();
            onda.Parar();
            Soltar();
            foreach (Programa p in programas) p.Soltar();
            nuc.VentanaCerrada();
        }

        /// <summary>Dibuja cada página en un PNG. La ventana no llega a existir, así que no quita el teclado a nadie.</summary>
        public void Capturar(string carpeta)
        {
            FrameworkElement c = (FrameworkElement)w.Content;
            w.Content = null;
            c.Resources = w.Resources;
            TextElement.SetForeground(c, w.Foreground); TextElement.SetFontFamily(c, w.FontFamily); TextElement.SetFontSize(c, w.FontSize); TextElement.SetFontStretch(c, w.FontStretch);
            c.UseLayoutRounding = true;
            Grid g = new Grid();
            g.Background = w.Background; g.Children.Add(c);
            Size t = new Size(w.Width, w.Height);
            foreach (string p in Paginas)
            {
                Q<RadioButton>("Nav" + p).IsChecked = true;
                VerPagina(p); CadaSegundo();
                g.Measure(t); g.Arrange(new Rect(t)); g.UpdateLayout();
                Pintar(0.8, 0.45, 0.5, false, p == "Micro");
                g.UpdateLayout();
                RenderTargetBitmap b = new RenderTargetBitmap((int)t.Width, (int)t.Height, 96, 96, PixelFormats.Pbgra32);
                b.Render(g);
                PngBitmapEncoder e = new PngBitmapEncoder();
                e.Frames.Add(BitmapFrame.Create(b));
                using (FileStream f = File.Create(System.IO.Path.Combine(carpeta, p + ".png"))) e.Save(f);
            }
        }
    }
}
