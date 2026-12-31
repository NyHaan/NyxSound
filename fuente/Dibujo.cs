// Los G435 dibujados en la ventana, calcados de la foto de frente de Logitech, puestos en la calavera del fondo.
// Cada lado se ilumina con lo que suena en él: por dentro de la almohadilla, en la junta y en el cable rizado.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NyxSound
{
    class DibujoAudifonos
    {
        // Las medidas son las de la foto: x desde el eje hacia fuera, y desde lo alto de la diadema. Lienzo de 720 x 670.
        const double Eje = 360, Baja = 12, Giro = -25, Grueso = 3.9, Fino = 2.8;
        static readonly Brush Tinta = P("#C9CDDB"), Fondo = P("#19191B"), Concha = P("#242429"), Tecla = P("#2E2F36"), Goma = P("#34353D"), Apagada = P("#5A5C68"), Hueco = P("#101012");

        // Capas ya pintadas, de abajo arriba: audífonos apagados, cada lado encendido y la diadema. Con el sonido solo cambia
        // cuánto se ve la encendida; redibujarlo todo gastaba el triple de procesador.
        readonly Canvas todo;
        readonly Canvas[] alto = new Canvas[2];
        Canvas lienzo; // la capa donde se está dibujando
        bool encendida;
        readonly List<Path> luz = new List<Path>(), hilo = new List<Path>(), hiloBajo = new List<Path>();
        readonly HashSet<Path> rellenos = new HashSet<Path>();
        readonly Path[] micros = new Path[2];
        readonly Path tachon;
        readonly double[] nivel = new double[3];
        string estado; Brush color; // lo último pintado

        static Brush P(string s) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b; }

        /// <summary>Curva suave que pasa por los puntos de cada tramo; entre tramo y tramo, línea recta.</summary>
        static Geometry Calco(bool cerrada, bool izquierda, params double[][] tramos)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open())
                for (int t = 0; t < tramos.Length; t++)
                {
                    double[] v = tramos[t];
                    int n = v.Length / 2;
                    Func<int, Point> p = delegate(int i) { i = Math.Max(0, Math.Min(n - 1, i)); return new Point(v[i * 2], v[i * 2 + 1]); };
                    if (t == 0) s.BeginFigure(p(0), true, cerrada); else s.LineTo(p(0), true, true);
                    for (int i = 0; i + 1 < n; i++) s.BezierTo(p(i) + (p(i + 1) - p(i - 1)) / 6, p(i + 1) - (p(i + 2) - p(i)) / 6, p(i + 1), true, true);
                }
            g.Transform = new MatrixTransform(izquierda ? -1 : 1, 0, 0, 1, Eje, Baja);
            return g;
        }

        /// <summary>Una pieza de la copa. En la foto cuelgan hacia dentro; puestos, giran en el brazo hasta quedar rectas.</summary>
        static Geometry Copa(bool cerrada, bool izquierda, params double[][] tramos)
        {
            Geometry g = Calco(cerrada, izquierda, tramos);
            Matrix m = Matrix.Identity;
            m.RotateAt(Giro, 258, 312);
            m.Append(g.Transform.Value);
            g.Transform = new MatrixTransform(m);
            return g;
        }

        Path Traza(Geometry g, Brush relleno, Brush borde, double grosor)
        {
            Path p = new Path();
            p.Data = g; p.Fill = relleno; p.Stroke = borde; p.StrokeThickness = grosor;
            p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round; p.StrokeLineJoin = PenLineJoin.Round;
            lienzo.Children.Add(p);
            return p;
        }
        void Luz(Path p, double cuanta) { p.Opacity = encendida ? cuanta : 0; if (encendida) luz.Add(p); }
        void Hilo(Path p) { (encendida ? hilo : hiloBajo).Add(p); }

        Canvas Capa(bool fija)
        {
            Canvas c = new Canvas();
            c.Width = todo.Width; c.Height = todo.Height;
            // 0.6 es lo que encoge la ventana el dibujo (432 de 720)
            if (fija) c.CacheMode = new BitmapCache(0.6 * VisualTreeHelper.GetDpi(todo).DpiScaleX);
            todo.Children.Add(c);
            return c;
        }

        static readonly double[]
            bandaFuera = { -281,209, -274,182, -249,126, -219,89, -169,44, -119,19, -69,7, 0,0, 69,7, 119,19, 169,44, 219,89, 249,126, 274,182, 281,209 },
            bandaDentro = { 238,196, 234,184, 209,133, 169,91, 119,58, 69,41, 0,35.5, -69,41, -119,58, -169,91, -209,133, -234,184, -238,196 },
            costura = { -258,180, -232,124, -204,86, -157,52, -110,30, -62,18, 0,12, 62,18, 110,30, 157,52, 204,86, 232,124, 258,180 },
            almohadilla = { 207,282, 232,293, 252,311, 255,341, 240,375, 219,410, 199,444, 169,488, 149,526, 119,578, 104,593, 82,589, 59,575, 47,557, 51,526, 69,478, 99,416, 129,368, 159,324, 184,293, 207,282 },
            junta = { 250,306, 255,341, 240,375, 219,410, 199,444, 169,488, 149,526, 119,578, 106,593 },
            canto = { 206,285, 204,314, 169,389, 119,471, 78,535, 58,570 },
            boca = { 177,330, 152,356, 119,421, 90,482, 68,528, 83,508, 112,460, 146,396, 168,356, 177,330 },
            copaFuera = { 250,308, 262,313, 277,324, 279,352, 286,405, 288,446, 267,502, 236,556, 214,576, 174,601, 137,609, 111,598 },
            copaDentro = { 104,593, 119,578, 149,526, 169,488, 199,444, 219,410, 240,375, 255,341, 250,308 },
            aro = { 274,352, 259,388, 219,464, 184,526, 160,580, 150,606 },
            cable = { 254,214, 262,221, 245,232, 240,239, 266,244, 268,251, 241,262, 239,269, 266,273, 268,280, 243,291, 242,298, 262,302, 264,312 };
        static readonly double[] brazo1 = { 262,206, 281,209 }, brazo2 = { 319,305, 320,333, 309,362, 300,410, 284,462 }, brazo3 = { 274,420, 283,388, 298,330, 301,307 }, brazo4 = { 266,226 };

        public DibujoAudifonos(Canvas c)
        {
            todo = c;
            lienzo = Capa(true);
            Geometry banda = Calco(true, false, bandaFuera, bandaDentro);
            Traza(banda, Fondo, Fondo, 18); // reborde oscuro, para que se recorte sobre las manos
            foreach (bool e in new bool[] { true, false })
            {
                Traza(Calco(true, e, brazo1, brazo2, brazo3, brazo4), Fondo, Fondo, 18);
                Traza(Copa(true, e, copaFuera, copaDentro), Fondo, Fondo, 18); Traza(Copa(true, e, almohadilla), Fondo, Fondo, 18);
            }
            Lado(true); Lado(false); // el lado izquierdo, a la izquierda: como si los llevaras puestos
            encendida = true;
            for (int i = 0; i < 2; i++) { lienzo = alto[i] = Capa(true); Lado(i == 0); }
            lienzo = Capa(true);
            Traza(banda, Concha, Tinta, Grueso);
            Path tela = Traza(Calco(false, false, costura), null, Apagada, 2.4);
            tela.StrokeDashArray = new DoubleCollection(new double[] { 3, 4 });
            for (int i = 0; i < 2; i++)
            {
                // Lengüeta con la letra, como en los de verdad
                bool e = i == 0;
                Traza(Calco(true, e, new double[] { 226,181 }, new double[] { 246,174 }, new double[] { 261,214 }, new double[] { 240,218 }), Tinta, Fondo, 2);
                TextBlock t = new TextBlock();
                t.Text = e ? "L" : "R"; t.FontSize = 25; t.FontWeight = FontWeights.Bold; t.Foreground = Tinta; t.Width = 30; t.TextAlignment = TextAlignment.Center;
                Canvas.SetLeft(t, Eje + (e ? -1 : 1) * 322 - 15); Canvas.SetTop(t, Baja + 232);
                lienzo.Children.Add(t);
            }
            lienzo = Capa(false);
            // Ranuras de la copa izquierda, donde van los micrófonos
            micros[0] = Traza(Copa(true, true, new double[] { 219,548 }, new double[] { 238,512 }, new double[] { 246,516 }, new double[] { 227,553 }), Fondo, Tinta, 2.4);
            micros[1] = Traza(Copa(true, true, new double[] { 158,583 }, new double[] { 176,549 }, new double[] { 186,554 }, new double[] { 168,589 }), Fondo, Tinta, 2.4);
            tachon = Traza(Copa(false, true, new double[] { 252, 520, 152, 581 }), null, Tinta, 5);
            tachon.Visibility = Visibility.Hidden;
        }

        void Lado(bool e)
        {
            Traza(Calco(true, e, brazo1, brazo2, brazo3, brazo4), Tecla, Tinta, Fino);
            foreach (int k in new int[] { 0, 1, 2 }) Traza(Calco(false, e, new double[] { 312, 325 + k * 8, 319, 325 + k * 8 }), null, Tinta, 2.4); // muescas del brazo
            // Cable rizado, el detalle de color de los de verdad
            Traza(Calco(false, e, cable), null, Fondo, 12);
            Luz(Traza(Calco(false, e, cable), null, null, 15), 0.4);
            Hilo(Traza(Calco(false, e, cable), null, Apagada, 5.4));

            Geometry copa = Copa(true, e, copaFuera, copaDentro);
            Traza(copa, Concha, null, 0);
            Path borde = Traza(Copa(false, e, aro), null, Apagada, Fino);
            borde.Clip = copa;
            Traza(copa, null, Tinta, Grueso);
            // Junta entre copa y almohadilla: resplandor ancho por debajo y línea por encima
            foreach (double g in new double[] { 40, 20 })
            {
                Path p = Traza(Copa(false, e, junta), null, null, g);
                p.Clip = copa;
                Luz(p, g > 30 ? 0.35 : 0.6);
            }
            Traza(Copa(true, e, almohadilla), Goma, Tinta, Grueso);
            Hilo(Traza(Copa(false, e, junta), null, Apagada, 4.4));
            Path cos = Traza(Copa(false, e, canto), null, Apagada, 2.4);
            cos.StrokeDashArray = new DoubleCollection(new double[] { 3, 3 });
            // Hueco de la oreja: de ahí sale el sonido
            Traza(Copa(true, e, boca), Hueco, Tinta, Fino);
            Luz(Traza(Copa(true, e, boca), null, null, 12), 0.35);
            Path llena = Traza(Copa(true, e, boca), null, null, 0);
            Luz(llena, 1); rellenos.Add(llena);
        }

        /// <summary>Niveles de 0 a 1. Suben de golpe y bajan poco a poco, como una aguja.</summary>
        public void Mover(double izq, double der, double micro, bool mudo, bool microMudo, bool hay, Brush acento)
        {
            double[] v = { izq, der, micro };
            for (int i = 0; i < 3; i++) nivel[i] = v[i] >= nivel[i] ? v[i] : Math.Max(v[i], nivel[i] - 0.065);
            bool luce = hay && !mudo, oye = hay && !microMudo && nivel[2] > 0.12;
            for (int i = 0; i < 2; i++) alto[i].Opacity = luce ? Math.Round(nivel[i] * 16) / 16 : 0; // a escalones: si no cambia, no se redibuja
            string e = luce + "," + oye + "," + microMudo;
            if (e == estado && acento == color) return;
            estado = e; color = acento;
            foreach (Path p in luz) if (rellenos.Contains(p)) p.Fill = acento; else p.Stroke = acento;
            foreach (Path p in hilo) p.Stroke = acento;
            foreach (Path p in hiloBajo) { p.Stroke = luce ? acento : Apagada; p.Opacity = luce ? 0.6 : 1; }
            foreach (Path m in micros) m.Fill = oye ? acento : Fondo;
            tachon.Visibility = microMudo ? Visibility.Visible : Visibility.Hidden;
        }
    }
}
