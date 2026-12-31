// Historial de la batería: cuánto se usa entre lectura y lectura, cuánto queda y cuánto dura de verdad una carga.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NyxSound
{
    public class Punto
    {
        public DateTime Cuando;  // hora universal
        public int Mv, Pc;
        public double Uso;       // minutos de uso desde la lectura anterior
    }

    /// <summary>De una carga a la siguiente.</summary>
    public class Tramo
    {
        public DateTime Desde, Hasta;
        public int De, A;
        public double Min;
        public int Gasto { get { return Math.Max(0, De - A); } }
        /// <summary>Lo que duraría entera, en minutos; 0 si aún hay poco para saberlo o sale algo imposible.</summary>
        public double Completa
        {
            get
            {
                if (Gasto < 5 || Min < 20) return 0;
                double m = Min / Gasto * 100;
                // Fuera de esto no es real: se usaron con el móvil, o la app no estaba abierta para contar
                return m < 4 * 60 || m > 40 * 60 ? 0 : m;
            }
        }
    }

    public class Historial
    {
        public const double SegunLogitech = 18 * 60; // minutos que promete el fabricante
        const int Subida = 6;    // si sube más que esto, se cargaron; menos es el voltaje, que se recupera al descansar
        const int Maximo = 3000; // lecturas que se guardan
        readonly string ruta;
        public readonly List<Punto> Puntos = new List<Punto>();
        /// <summary>Minutos de uso desde la última lectura.</summary>
        public double Pendiente;

        /// <param name="ruta">null para no guardar nada.</param>
        public Historial(string ruta)
        {
            this.ruta = ruta;
            if (ruta == null || !File.Exists(ruta)) return;
            foreach (string l in File.ReadAllLines(ruta))
            {
                string[] p = l.Split(';');
                DateTime d; int mv; double uso;
                if (p.Length < 4 || !DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d)
                    || !int.TryParse(p[1], out mv) || !Protocolo.Creible(mv) || !double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out uso)) continue;
                Punto x = new Punto(); x.Cuando = d; x.Mv = mv; x.Pc = Protocolo.Porcentaje(mv); x.Uso = Math.Max(0, uso);
                Puntos.Add(x);
            }
        }

        public void Guardar()
        {
            if (ruta == null) return;
            StringBuilder s = new StringBuilder("fecha;milivoltios;porcentaje;minutos de uso desde la anterior\r\n");
            foreach (Punto p in Puntos) s.AppendFormat(CultureInfo.InvariantCulture, "{0:yyyy-MM-ddTHH:mm:ssZ};{1};{2};{3:0.#}\r\n", p.Cuando, p.Mv, p.Pc, p.Uso);
            // Primero a otro archivo: si el PC se apaga a mitad, no se pierde lo que había
            string t = ruta + ".nuevo";
            File.WriteAllText(t, s.ToString(), new UTF8Encoding(true));
            if (File.Exists(ruta)) File.Replace(t, ruta, null); else File.Move(t, ruta);
        }

        public void Anotar(DateTime cuando, int mv)
        {
            Punto p = new Punto();
            p.Cuando = cuando; p.Mv = mv; p.Pc = Protocolo.Porcentaje(mv); p.Uso = Pendiente;
            Punto u = Puntos.Count == 0 ? null : Puntos[Puntos.Count - 1];
            // Dos lecturas seguidas son la misma, repetida: vale la última
            if (u != null && (cuando - u.Cuando).TotalMinutes < 3) { p.Uso += u.Uso; Puntos.RemoveAt(Puntos.Count - 1); }
            Puntos.Add(p);
            Pendiente = 0;
            if (Puntos.Count > Maximo) Puntos.RemoveRange(0, Puntos.Count - Maximo);
        }

        public List<Tramo> Tramos()
        {
            List<Tramo> l = new List<Tramo>();
            Tramo t = null;
            foreach (Punto p in Puntos)
            {
                if (t == null || p.Pc - t.A >= Subida)
                {
                    t = new Tramo(); t.Desde = t.Hasta = p.Cuando; t.De = t.A = p.Pc; // el uso de antes mezcla gastar y cargar: no cuenta
                    l.Add(t);
                    continue;
                }
                t.Hasta = p.Cuando; t.A = p.Pc; t.Min += p.Uso;
            }
            return l;
        }

        /// <summary>Lo que dura de verdad una carga entera, en minutos, según las últimas; 0 si aún no se sabe.</summary>
        public double DuracionReal()
        {
            double min = 0, gasto = 0;
            List<Tramo> l = Tramos();
            for (int i = l.Count - 1, n = 0; i >= 0 && n < 8; i--)
                if (l[i].Completa > 0) { min += l[i].Min; gasto += l[i].Gasto; n++; }
            return gasto >= 10 && min >= 45 ? min / gasto * 100 : 0;
        }

        /// <summary>Minutos que quedan de uso, o -1 si nunca se leyó. Mientras no se sepa la duración real, usa la del fabricante.</summary>
        public double Quedan()
        {
            if (Puntos.Count == 0) return -1;
            double real = DuracionReal();
            return Math.Max(0, Puntos[Puntos.Count - 1].Pc / 100.0 * (real > 0 ? real : SegunLogitech) - Pendiente);
        }

        /// <summary>Uso desde la última carga, en minutos.</summary>
        public double UsadosAhora()
        {
            List<Tramo> l = Tramos();
            return (l.Count == 0 ? 0 : l[l.Count - 1].Min) + Pendiente;
        }

        /// <summary>«40 min», «1 h 30», «7 h». A partir de 5 horas, sin minutos: no hay tanta precisión.</summary>
        public static string Horas(double min)
        {
            if (min < 1) return "0 min";
            if (min < 57.5) return Math.Max(1, min < 10 ? Math.Round(min) : Math.Round(min / 5) * 5) + " min";
            if (min >= 300) return Math.Round(min / 60) + " h";
            int m = (int)Math.Round(min / 10) * 10;
            return m / 60 + " h" + (m % 60 == 0 ? "" : " " + m % 60);
        }
    }
}
