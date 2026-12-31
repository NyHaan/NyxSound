// Lo que sigue vivo junto al reloj: batería, avisos y ajustes. La ventana se crea solo cuando se abre.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace NyxSound
{
    public class Ini
    {
        readonly string ruta;
        readonly SortedDictionary<string, string> v = new SortedDictionary<string, string>();
        public Ini(string archivo)
        {
            ruta = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, archivo);
            if (!File.Exists(ruta)) return;
            foreach (string l in File.ReadAllLines(ruta))
            {
                int i = l.IndexOf('=');
                if (i > 0) v[l.Substring(0, i)] = l.Substring(i + 1);
            }
        }
        public string Texto(string k, string def) { string s; return v.TryGetValue(k, out s) ? s : def; }
        public int Num(string k, int def) { int n; return int.TryParse(Texto(k, ""), out n) ? n : def; }
        public void Poner(string k, object x) { v[k] = Convert.ToString(x, CultureInfo.InvariantCulture); }
        public void Guardar()
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> p in v) sb.AppendLine(p.Key + "=" + p.Value);
            File.WriteAllText(ruta, sb.ToString());
        }
    }

    /// <summary>Cuándo toca leer la batería sola. Sin reloj ni aparatos, para poder probarlo.</summary>
    public class Turno
    {
        public const double Cada = 30 * 60, Reintento = 5 * 60;
        public const int MaxFallos = 3; // después, solo a mano: insistir corta el sonido para nada
        double ultima = double.NegativeInfinity, intento = double.NegativeInfinity;
        public int Fallos { get; private set; }

        public void Empezar(double hace) { ultima = -hace; }
        public bool Toca(double seg) { return Fallos < MaxFallos && seg - ultima >= Cada && seg - intento >= Reintento; }
        public void Hecho(double seg, bool bien) { intento = seg; if (bien) { ultima = seg; Fallos = 0; } else Fallos++; }
        public void Reiniciar() { Fallos = 0; intento = double.NegativeInfinity; }
    }

    class Nucleo
    {
        public const int Limite = 15;
        const string ClaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public readonly Ini Cfg = new Ini("ajustes.ini");
        public event Action Cambio;          // batería o conexión
        public event Action CambioAparatos;  // se enchufó o quitó algo

        public bool HayReceptor { get; private set; }
        public bool Leyendo { get; private set; }
        public int Carga { get; private set; }  // -1 = nunca leída
        public int Mv { get; private set; }
        public DateTime Cuando { get; private set; }
        public string Problema { get; private set; }

        readonly Dispatcher hilo = Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer latido, calma;
        readonly WF.NotifyIcon bandeja = new WF.NotifyIcon();
        readonly Turno turno = new Turno();
        readonly bool muestra;
        public readonly Historial Historial;
        HwndSource oculto;
        Principal ventana;
        bool mirando, avisado;
        double ultimoTic = double.NegativeInfinity;
        int tics;

        /// <param name="capturas">Carpeta donde sacar capturas, o null. Con capturas no hay icono, ni lecturas, ni se guarda nada.</param>
        public Nucleo(string capturas)
        {
            muestra = capturas != null;
            Carga = -1; Problema = "";
            DateTime d;
            int mv = Cfg.Num("bat.mv", 0);
            if (Protocolo.Creible(mv) && DateTime.TryParse(Cfg.Texto("bat.cuando", ""), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d))
            {
                Mv = mv; Carga = Protocolo.Porcentaje(mv); Cuando = d;
                turno.Empezar(Math.Max(0, (DateTime.UtcNow - d).TotalSeconds) - Ahora);
            }
            Historial = new Historial(Path.Combine(capturas ?? AppDomain.CurrentDomain.BaseDirectory, "historial.csv"));
            if (Historial.Puntos.Count == 0 && Carga >= 0 && !muestra) Historial.Anotar(Cuando, Mv);
            if (muestra && Historial.Puntos.Count > 0) { Punto u = Historial.Puntos[Historial.Puntos.Count - 1]; Mv = u.Mv; Carga = u.Pc; Cuando = u.Cuando; }
            Historial.Pendiente = Math.Max(0, Cfg.Num("uso.pendiente", 0));
            HayReceptor = Receptor.Presente();
            latido = Reloj(60000, delegate { Mirar(); });
            calma = Reloj(1500, delegate { calma.Stop(); AlCambiarAparatos(); });
            if (muestra) return;
            bandeja.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            bandeja.ContextMenu = new WF.ContextMenu(new WF.MenuItem[] {
                new WF.MenuItem("Abrir", delegate { Mostrar(); }), new WF.MenuItem("Leer batería", delegate { Leer(); }), new WF.MenuItem("Salir", delegate { Salir(); }) });
            bandeja.MouseClick += delegate(object s, WF.MouseEventArgs e) { if (e.Button == WF.MouseButtons.Left) Mostrar(); };
        }

        public static DispatcherTimer Reloj(int ms, EventHandler h)
        {
            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(ms);
            t.Tick += h;
            return t;
        }

        static double Ahora { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }

        public void Arrancar(bool enSegundoPlano)
        {
            // Ventana invisible: solo sirve para que Windows avise cuando se conecta o desconecta algo.
            HwndSourceParameters p = new HwndSourceParameters("NyxSound.Avisos", 0, 0);
            p.WindowStyle = unchecked((int)0x80000000);
            oculto = new HwndSource(p);
            oculto.AddHook(delegate(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool ok)
            {
                if (msg == 0x0219) { calma.Stop(); calma.Start(); } // llegan muchos avisos seguidos: se espera al último
                return IntPtr.Zero;
            });
            try { if (IniciaConWindows()) PonerInicio(true); } catch (Exception e) { Debug.WriteLine(e); } // por si se movió la carpeta
            Avisar();
            bandeja.Visible = true;
            latido.Start();
            if (enSegundoPlano) Aligerar(); else Mostrar();
        }

        public void Mostrar()
        {
            if (ventana == null) ventana = new Principal(this);
            ventana.Mostrar();
        }

        public void VentanaCerrada()
        {
            ventana = null;
            if (Cfg.Num("bandeja", 1) != 1) { Salir(); return; }
            hilo.BeginInvoke(new Action(Aligerar), DispatcherPriority.ApplicationIdle);
        }

        void Aligerar()
        {
            if (ventana != null) return;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        }

        /// <summary>Si hay una lectura en marcha, su hilo termina antes de que se cierre el programa.</summary>
        public void Salir()
        {
            latido.Stop(); calma.Stop();
            Guardar();
            bandeja.Dispose();
            Application.Current.Shutdown();
        }

        public void Guardar()
        {
            if (muestra) return;
            Cfg.Poner("uso.pendiente", (int)Math.Round(Historial.Pendiente));
            try { Cfg.Guardar(); } catch (Exception e) { Debug.WriteLine(e); }
        }

        void AlCambiarAparatos()
        {
            bool hay = Receptor.Presente();
            if (hay && !HayReceptor) turno.Reiniciar();
            HayReceptor = hay;
            if (!hay) Problema = "";
            Avisar();
            Action a = CambioAparatos;
            if (a != null) a();
        }

        // ---------- batería ----------

        public bool SolaActiva { get { return Cfg.Num("sola", 1) == 1; } }
        /// <summary>La primera lectura siempre la pide el usuario, para que sepa qué es ese corte.</summary>
        public bool Estrenada { get { return Cfg.Num("estrenada", 0) == 1; } }

        /// <summary>Una vez por minuto: cuenta el uso y, si toca y nadie lo va a notar, lee la batería.</summary>
        void Mirar()
        {
            if (mirando) return;
            mirando = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool? uso = SonidoEnUso();
                hilo.BeginInvoke(new Action(delegate
                {
                    mirando = false;
                    double ahora = Ahora, paso = ahora - ultimoTic;
                    ultimoTic = ahora;
                    if (HayReceptor && uso == true && paso < 150) Historial.Pendiente += paso / 60; // más de eso: el PC estuvo suspendido
                    if (++tics % 5 == 0) Guardar(); // por si el PC se apaga de golpe
                    if (uso == false && SolaActiva && Estrenada && HayReceptor && !Leyendo && turno.Toca(ahora)) Leer();
                    else Avisar();
                }));
            });
        }

        /// <summary>true si suena algo o algún programa tiene abierto el micro (una llamada, aunque nadie hable); null si no se pudo mirar. Tarda un cuarto de segundo.</summary>
        public static bool? SonidoEnUso()
        {
            try
            {
                foreach (bool captura in new bool[] { true, false })
                    foreach (Aparato a in Sonido.Lista(captura))
                    {
                        if (!a.EsG435) continue;
                        if (captura) { if (Sonido.EnUso(a.Id)) return true; continue; }
                        using (Control c = new Control(a))
                            for (int i = 0; i < 12; i++)
                            {
                                float x, y;
                                c.Nivel(out x, out y);
                                if (Math.Max(x, y) > 0.0005f) return true;
                                Thread.Sleep(20);
                            }
                    }
                return false;
            }
            catch (Exception e) { Debug.WriteLine(e); return null; }
        }

        public void Leer()
        {
            if (Leyendo || muestra) return;
            Leyendo = true; Problema = "";
            Avisar();
            Thread t = new Thread(delegate()
            {
                int mv = -1;
                Lectura r;
                try { r = Receptor.Leer(out mv); } catch (Exception e) { Debug.WriteLine(e); r = Lectura.SinRespuesta; }
                hilo.BeginInvoke(new Action(delegate { Recibir(r, mv); }));
            });
            t.Start(); // en primer plano: el programa no puede cerrarse con el sonido cortado
        }

        void Recibir(Lectura r, int mv)
        {
            Leyendo = false;
            HayReceptor = r != Lectura.SinReceptor;
            turno.Hecho(Ahora, r == Lectura.Bien || r == Lectura.Apagados);
            Problema = r == Lectura.Apagados ? "Los audífonos están apagados" : r == Lectura.SinRespuesta ? "El receptor no contestó. Si se repite, desenchúfalo y enchúfalo" : "";
            if (r == Lectura.Bien)
            {
                Mv = mv; Carga = Protocolo.Porcentaje(mv); Cuando = DateTime.UtcNow;
                Cfg.Poner("bat.mv", mv); Cfg.Poner("bat.cuando", Cuando.ToString("o", CultureInfo.InvariantCulture)); Cfg.Poner("estrenada", 1);
                Historial.Anotar(Cuando, mv);
                try { Historial.Guardar(); } catch (Exception e) { Debug.WriteLine(e); }
                Guardar();
                if (Carga > Limite) avisado = false;
                else if (!avisado && Cfg.Num("avisar", 1) == 1)
                {
                    avisado = true;
                    bandeja.ShowBalloonTip(8000, "NyxSound", "A los audífonos les queda un " + Carga + " %. Toca cargarlos.", WF.ToolTipIcon.Warning);
                }
            }
            Avisar();
        }

        public string Antiguedad { get { return Carga < 0 ? "" : Hace((DateTime.UtcNow - Cuando).TotalMinutes); } }

        public static string Hace(double min)
        {
            if (min < 1.5) return "leída ahora mismo";
            if (min < 60) return "leída hace " + (int)Math.Round(min) + " min";
            int h = (int)Math.Round(min / 60);
            if (h < 24) return h == 1 ? "leída hace 1 hora" : "leída hace " + h + " horas";
            int d = (int)Math.Round(min / 1440);
            return d == 1 ? "leída ayer" : "leída hace " + d + " días";
        }

        void Avisar()
        {
            string t = !HayReceptor ? "NyxSound: receptor no conectado" : Carga < 0 ? "NyxSound" : "NyxSound: batería " + Carga + " %, quedan " + NyxSound.Historial.Horas(Historial.Quedan());
            if (!muestra) bandeja.Text = t.Length > 63 ? t.Substring(0, 63) : t; // Windows no admite más
            Action a = Cambio;
            if (a != null) a();
        }

        // ---------- inicio con Windows ----------

        public static bool IniciaConWindows()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ClaveRun)) return k != null && k.GetValue("NyxSound") != null;
        }

        public static void PonerInicio(bool si)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ClaveRun))
                if (si) k.SetValue("NyxSound", "\"" + Assembly.GetExecutingAssembly().Location + "\" --bandeja");
                else k.DeleteValue("NyxSound", false);
        }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
    }
}
