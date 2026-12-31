// Estética de grabado: letras arañadas, marco de espinas y grano de papel.
// Todo se dibuja por código una sola vez y queda como imagen, para que no cueste nada al usar la app.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NyxSound
{
    /// <summary>Texto en mayúsculas con las letras calcadas a mano (letras.txt: letra|ancho|trazo, con 100 de alto).</summary>
    public class Letras : FrameworkElement
    {
        class Signo { public double Ancho; public Geometry Trazo; }
        static readonly Dictionary<char, Signo> Alfabeto = Cargar();
        static readonly Geometry Tilde = Geometry.Parse("M 40,-7 L 58,-27 L 66,-24 L 47,-5 Z");
        const double Hueco = 10, Espacio = 42, Sobre = 0.26; // Sobre: sitio para las tildes

        public static readonly DependencyProperty TextoProperty = DependencyProperty.Register("Texto", typeof(string), typeof(Letras),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty AltoProperty = DependencyProperty.Register("Alto", typeof(double), typeof(Letras),
            new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Letras),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

        public string Texto { get { return (string)GetValue(TextoProperty); } set { SetValue(TextoProperty, value); } }
        public double Alto { get { return (double)GetValue(AltoProperty); } set { SetValue(AltoProperty, value); } }
        public Brush Foreground { get { return (Brush)GetValue(ForegroundProperty); } set { SetValue(ForegroundProperty, value); } }

        static Dictionary<char, Signo> Cargar()
        {
            Dictionary<char, Signo> d = new Dictionary<char, Signo>();
            using (StreamReader r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("letras.txt")))
                for (string l = r.ReadLine(); l != null; l = r.ReadLine())
                {
                    string[] p = l.Split('|');
                    if (p.Length != 3) continue;
                    Signo s = new Signo();
                    s.Ancho = double.Parse(p[1], CultureInfo.InvariantCulture);
                    s.Trazo = Geometry.Parse("F0 " + p[2]);
                    s.Trazo.Freeze();
                    d[p[0][0]] = s;
                }
            return d;
        }

        static char Base(char c)
        {
            int i = "ÁÉÍÓÚ".IndexOf(c);
            return i < 0 ? c : "AEIOU"[i];
        }

        protected override Size MeasureOverride(Size s)
        {
            double x = 0;
            foreach (char c in Texto) { Signo g; x += Alfabeto.TryGetValue(Base(c), out g) ? g.Ancho + Hueco : Espacio; }
            return new Size(Math.Max(0, x - Hueco) * Alto / 100, Alto * (1 + Sobre));
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // para poder pulsar entre los trazos
            double x = 0, e = Alto / 100;
            foreach (char c in Texto)
            {
                Signo g;
                if (!Alfabeto.TryGetValue(Base(c), out g)) { x += Espacio; continue; }
                dc.PushTransform(new MatrixTransform(e, 0, 0, e, x * e, Alto * Sobre));
                dc.DrawGeometry(Foreground, null, g.Trazo);
                if (Base(c) != c && c != 'Í') dc.DrawGeometry(Foreground, null, Tilde); // la I ya lleva una estrella encima
                dc.Pop();
                x += g.Ancho + Hueco;
            }
        }
    }

    static class Ornamentos
    {
        public static readonly Color ColorTinta = Color.FromRgb(0xC9, 0xCD, 0xDB), ColorPapel = Color.FromRgb(0x19, 0x19, 0x1B);
        static readonly Brush Tinta = Solido(ColorTinta, 255), Media = Solido(ColorTinta, 150), Floja = Solido(ColorTinta, 80), Papel = Solido(ColorPapel, 255);

        static Brush Solido(Color c, byte a) { SolidColorBrush b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)); b.Freeze(); return b; }
        static Pen Pluma(Brush b, double g)
        {
            Pen p = new Pen(b, g);
            p.StartLineCap = p.EndLineCap = PenLineCap.Round; p.LineJoin = PenLineJoin.Round;
            p.Freeze();
            return p;
        }

        static ImageSource Imagen(Visual referencia, double an, double al, Action<DrawingContext> dibujar)
        {
            DrawingVisual v = new DrawingVisual();
            using (DrawingContext dc = v.RenderOpen()) dibujar(dc);
            double e = VisualTreeHelper.GetDpi(referencia).DpiScaleX;
            RenderTargetBitmap b = new RenderTargetBitmap((int)Math.Ceiling(an * e), (int)Math.Ceiling(al * e), 96 * e, 96 * e, PixelFormats.Pbgra32);
            b.Render(v);
            b.Freeze();
            return b;
        }

        /// <summary>Grano de papel impreso, en una baldosa pequeña que se repite.</summary>
        public static Brush Grano()
        {
            const int n = 160;
            byte[] p = new byte[n * n * 4];
            Random r = new Random(7);
            for (int i = 0; i < n * n; i++)
            {
                double x = r.NextDouble();
                byte a = (byte)(x > 0.992 ? 38 : x > 0.93 ? 17 : x > 0.6 ? 6 : 0);
                p[i * 4] = p[i * 4 + 1] = p[i * 4 + 2] = p[i * 4 + 3] = a; // blanco premultiplicado
            }
            ImageBrush b = new ImageBrush(BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, p, n * 4));
            b.TileMode = TileMode.Tile; b.ViewportUnits = BrushMappingMode.Absolute; b.Viewport = new Rect(0, 0, n, n);
            b.Freeze();
            return b;
        }

        // ---------- calavera de fondo ----------

        public static ImageSource Escena(Visual v) { return Imagen(v, 460, 690, DibujarEscena); }

        /// <summary>Calavera de letras que mandó el usuario (calavera.png: solo tinta, sin fondo). Va colocada para que lleve los audífonos puestos.</summary>
        static void DibujarEscena(DrawingContext dc)
        {
            const double e = 0.69;
            BitmapFrame b = BitmapFrame.Create(Assembly.GetExecutingAssembly().GetManifestResourceStream("calavera.png"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            double x0 = 230 - 199 * e, y0 = 85;
            // Sombra con su silueta, para que las cuencas queden negras y el color solo la rodee
            Geometry s = Silueta(b);
            s.Transform = new MatrixTransform(e, 0, 0, e, x0, y0);
            foreach (double g in new double[] { 26, 17, 9 })
            {
                Pen p = new Pen(new SolidColorBrush(Color.FromArgb(60, 14, 14, 16)), g);
                p.LineJoin = PenLineJoin.Round;
                dc.DrawGeometry(null, p, s);
            }
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(235, 14, 14, 16)), null, s);
            DrawingGroup d = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(d, BitmapScalingMode.HighQuality);
            Rect r = new Rect(x0, y0, b.PixelWidth * e, b.PixelHeight * e);
            d.Children.Add(new ImageDrawing(b, r));
            d.Children.Add(new ImageDrawing(b, r)); // dos veces: al encogerla pierde brillo
            dc.DrawDrawing(d);
        }

        /// <summary>Contorno de lo dibujado, de lado a lado cada 8 píxeles y suavizado.</summary>
        static Geometry Silueta(BitmapSource b)
        {
            FormatConvertedBitmap f = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            int an = f.PixelWidth, al = f.PixelHeight, n = al / 8;
            byte[] p = new byte[an * al * 4];
            f.CopyPixels(p, an * 4, 0);
            double[] a = new double[n], z = new double[n];
            for (int i = 0; i < n; i++)
            {
                int x1 = an, x2 = 0;
                for (int y = i * 8; y < i * 8 + 8; y++)
                    for (int x = 0; x < an; x++) if (p[(y * an + x) * 4 + 3] > 90) { x1 = Math.Min(x1, x); x2 = Math.Max(x2, x); }
                a[i] = x1 <= x2 ? x1 : an / 2; z[i] = x1 <= x2 ? x2 : an / 2;
            }
            PointCollection izq = new PointCollection(), todo = new PointCollection();
            for (int i = 0; i < n; i++)
            {
                double sa = 0, sz = 0; int c = 0;
                for (int k = Math.Max(0, i - 2); k <= Math.Min(n - 1, i + 2); k++) { sa += a[k]; sz += z[k]; c++; }
                izq.Add(new Point(sa / c, i * 8 + 4)); todo.Add(new Point(sz / c, i * 8 + 4));
            }
            for (int i = n - 1; i >= 0; i--) todo.Add(izq[i]);
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open()) { s.BeginFigure(todo[0], true, true); s.PolyLineTo(todo, true, true); }
            return g;
        }

        /// <summary>Estrella de ocho puntas: cuatro largas y cuatro cortas.</summary>
        public static Geometry FormaEstrella(Point c, double radio, double hueco = 0.13)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open())
                for (int i = 0; i < 16; i++)
                {
                    double t = i * Math.PI / 8, q = i % 4 == 0 ? radio : i % 2 == 0 ? radio * (hueco + 0.29) : radio * hueco;
                    Point p = new Point(c.X + Math.Sin(t) * q, c.Y - Math.Cos(t) * q);
                    if (i == 0) s.BeginFigure(p, true, true); else s.LineTo(p, true, false);
                }
            g.Freeze();
            return g;
        }
        static void Estrella(DrawingContext dc, Point c, double radio, Brush b) { dc.DrawGeometry(b, null, FormaEstrella(c, radio)); }

        // ---------- marco del panel ----------

        const double Sale = 44; // lo que asoman las espinas por la izquierda; MarcoPanel lleva ese margen negativo

        public static ImageSource Marco(Visual v, double an, double al)
        {
            return Imagen(v, an + Sale, al, delegate(DrawingContext dc) { dc.PushTransform(new TranslateTransform(Sale, 0)); DibujarMarco(dc, an, al); });
        }

        static void DibujarMarco(DrawingContext dc, double an, double al)
        {
            const double izq = 4, arr = 44, m = 18;
            double der = an - m, aba = al - m;
            // La rama de espinas del usuario (espinas.png, enderezada) hace los cuatro lados: en cada uno, dos mitades que
            // salen de las esquinas y se juntan en el centro
            BitmapFrame rama = BitmapFrame.Create(Assembly.GetExecutingAssembly().GetManifestResourceStream("espinas.png"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            foreach (int sx in new int[] { 1, -1 })
                foreach (int sy in new int[] { 1, -1 })
                {
                    double x = sx > 0 ? izq : der, y = sy > 0 ? arr : aba;
                    // (a lo largo, a lo ancho) de la rama -> (hacia el centro, hacia dentro)
                    Rama(dc, rama, new Matrix(0, sy, sx, 0, x, y - sy * 16), (aba - arr) / 2 + 16, 88);
                    Rama(dc, rama, new Matrix(sx, 0, 0, -sy, x - sx * 12, y), (der - izq) / 2 + 12, 70); // algo más estrecha: arriba están los botones de la ventana
                }
        }

        static void Rama(DrawingContext dc, ImageSource rama, Matrix m, double largo, double ancho)
        {
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawImage(rama, new Rect(0, -ancho / 2, largo, ancho));
            dc.Pop();
        }

        /// <summary>Filete horizontal con una estrella en el centro y puntas curvadas.</summary>
        public static ImageSource Filete(Visual v, double an)
        {
            return Imagen(v, an, 16, delegate(DrawingContext dc)
            {
                foreach (int s in new int[] { -1, 1 })
                {
                    dc.PushTransform(new MatrixTransform(s, 0, 0, 1, s > 0 ? 0 : an, 0));
                    dc.DrawLine(Pluma(Media, 1), new Point(12, 8), new Point(an / 2 - 16, 8));
                    dc.DrawLine(Pluma(Floja, 1), new Point(26, 11), new Point(an / 2 - 28, 11));
                    dc.DrawGeometry(null, Pluma(Tinta, 1.2), Geometry.Parse("M 14,8 C 7,8 3,4 5,2 C 8,0 10,4 7,5 M 14,8 C 7,8 3,12 5,14 C 8,16 10,12 7,11"));
                    dc.Pop();
                }
                Estrella(dc, new Point(an / 2, 8), 8, Tinta);
            });
        }
    }
}
