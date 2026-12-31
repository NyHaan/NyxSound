// Sonidos de prueba y grabación corta del micro, directos a los G435 aunque no sean la salida de Windows.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NyxSound
{
    public static class Tonos
    {
        public const int Hz = 48000;
        // Bajito a propósito: con el volumen de Windows al máximo, un tono a plena potencia hace daño.
        const double Fuerza = 0.07;

        /// <summary>Dos toques suaves. Lado: -1 izquierdo, 0 los dos, 1 derecho.</summary>
        public static short[] Toque(int lado, double volumen)
        {
            return Crear(1.1, lado, volumen, delegate(double t) { return t < 0.5 ? 523.25 : 659.25; }, delegate(double t) { double u = t % 0.5; return t >= 1 ? 0 : Math.Min(1, u / 0.015) * Math.Exp(-u * 7); });
        }

        public const double DuraBarrido = 9;
        public static double FrecuenciaBarrido(double t) { return 20 * Math.Pow(1000, Math.Max(0, Math.Min(1, t / DuraBarrido))); } // de 20 Hz a 20 kHz

        public static short[] Barrido(double volumen)
        {
            return Crear(DuraBarrido, 0, volumen, FrecuenciaBarrido, delegate(double t) { return Math.Min(1, Math.Min(t / 0.1, (DuraBarrido - t) / 0.1)); });
        }

        static short[] Crear(double segundos, int lado, double volumen, Func<double, double> frecuencia, Func<double, double> forma)
        {
            int n = (int)(segundos * Hz);
            short[] p = new short[n * 2];
            double fase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Hz;
                fase += 2 * Math.PI * frecuencia(t) / Hz;
                short v = (short)(Math.Sin(fase) * forma(t) * Fuerza * volumen * 32767);
                if (lado <= 0) p[i * 2] = v;
                if (lado >= 0) p[i * 2 + 1] = v;
            }
            return p;
        }
    }

    /// <summary>Reproduce o graba en un hilo aparte. Solo una cosa a la vez.</summary>
    public class Onda
    {
        volatile bool parar;
        Thread hilo;

        public bool Ocupada { get { return hilo != null && hilo.IsAlive; } }
        public void Parar() { parar = true; }

        /// <summary>«fin» recibe null si fue bien o el motivo del fallo; se llama desde otro hilo.</summary>
        public void Tocar(short[] pcm, int canales, Action<string> fin)
        {
            Lanzar(delegate { return Reproducir(pcm, canales); }, fin);
        }

        public void Grabar(double segundos, Action<short[], string> fin)
        {
            short[] p = null;
            Lanzar(delegate { return Capturar(segundos, out p); }, delegate(string error) { fin(p, error); });
        }

        void Lanzar(Func<string> hacer, Action<string> fin)
        {
            if (Ocupada) return;
            parar = false;
            hilo = new Thread(delegate() { string e; try { e = hacer(); } catch (Exception x) { e = x.Message; } fin(e); });
            hilo.IsBackground = true;
            hilo.Start();
        }

        string Reproducir(short[] pcm, int canales)
        {
            int k = -1;
            for (int i = 0; i < N.waveOutGetNumDevs(); i++) { N.CAPS_SALIDA c; if (N.waveOutGetDevCaps(new IntPtr(i), out c, Marshal.SizeOf(typeof(N.CAPS_SALIDA))) == 0 && c.nombre.Contains("G435")) k = i; }
            if (k < 0) return "No encuentro los audífonos.";
            IntPtr h;
            N.FORMATO f = Formato(canales);
            if (N.waveOutOpen(out h, k, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) return "Otro programa no deja usar los audífonos.";
            using (Bloque b = new Bloque(pcm.Length * 2))
            {
                Marshal.Copy(pcm, 0, b.Datos, pcm.Length);
                try
                {
                    if (N.waveOutPrepareHeader(h, b.Cabecera, Bloque.Tam) != 0 || N.waveOutWrite(h, b.Cabecera, Bloque.Tam) != 0) return "No se pudo reproducir.";
                    while (!b.Hecho && !parar) Thread.Sleep(15);
                }
                finally { N.waveOutReset(h); N.waveOutUnprepareHeader(h, b.Cabecera, Bloque.Tam); N.waveOutClose(h); }
            }
            return null;
        }

        string Capturar(double segundos, out short[] pcm)
        {
            pcm = null;
            int k = -1;
            for (int i = 0; i < N.waveInGetNumDevs(); i++) { N.CAPS_ENTRADA c; if (N.waveInGetDevCaps(new IntPtr(i), out c, Marshal.SizeOf(typeof(N.CAPS_ENTRADA))) == 0 && c.nombre.Contains("G435")) k = i; }
            if (k < 0) return "No encuentro el micro de los audífonos.";
            IntPtr h;
            N.FORMATO f = Formato(1);
            if (N.waveInOpen(out h, k, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) return "Windows no deja usar el micro. Mira Configuración > Privacidad > Micrófono.";
            int n = (int)(segundos * Tonos.Hz);
            using (Bloque b = new Bloque(n * 2))
            {
                try
                {
                    if (N.waveInPrepareHeader(h, b.Cabecera, Bloque.Tam) != 0 || N.waveInAddBuffer(h, b.Cabecera, Bloque.Tam) != 0 || N.waveInStart(h) != 0) return "No se pudo grabar.";
                    DateTime limite = DateTime.UtcNow.AddSeconds(segundos + 3);
                    while (!b.Hecho && !parar && DateTime.UtcNow < limite) Thread.Sleep(15);
                    bool entero = b.Hecho;
                    if (!entero) return parar ? "Parado." : "El micro no manda sonido.";
                    pcm = new short[n];
                    Marshal.Copy(b.Datos, pcm, 0, n);
                }
                finally { N.waveInReset(h); N.waveInUnprepareHeader(h, b.Cabecera, Bloque.Tam); N.waveInClose(h); }
            }
            return null;
        }

        static N.FORMATO Formato(int canales)
        {
            N.FORMATO f = new N.FORMATO();
            f.tipo = 1; f.canales = (short)canales; f.hz = Tonos.Hz; f.bits = 16; f.bloque = (short)(canales * 2); f.porSegundo = f.hz * f.bloque;
            return f;
        }

        class Bloque : IDisposable
        {
            public static readonly int Tam = Marshal.SizeOf(typeof(N.CABECERA));
            public readonly IntPtr Datos, Cabecera;
            public Bloque(int bytes)
            {
                Datos = Marshal.AllocHGlobal(bytes); Cabecera = Marshal.AllocHGlobal(Tam);
                N.CABECERA c = new N.CABECERA(); c.datos = Datos; c.largo = bytes;
                Marshal.StructureToPtr(c, Cabecera, false);
            }
            public bool Hecho { get { return (Marshal.ReadInt32(Cabecera, (int)Marshal.OffsetOf(typeof(N.CABECERA), "estado")) & 1) != 0; } }
            public void Dispose() { Marshal.FreeHGlobal(Datos); Marshal.FreeHGlobal(Cabecera); }
        }

        static class N
        {
            [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct FORMATO { public short tipo, canales; public int hz, porSegundo; public short bloque, bits, extra; }
            [StructLayout(LayoutKind.Sequential)] public struct CABECERA { public IntPtr datos; public int largo, grabado; public IntPtr usuario; public int estado, vueltas; public IntPtr sig, reservado; }
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            public struct CAPS_SALIDA { public short a, b; public int v; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string nombre; public int formatos; public short canales, r; public int soporte; }
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            public struct CAPS_ENTRADA { public short a, b; public int v; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string nombre; public int formatos; public short canales, r; }
            [DllImport("winmm.dll")] public static extern int waveOutGetNumDevs();
            [DllImport("winmm.dll", CharSet = CharSet.Unicode)] public static extern int waveOutGetDevCaps(IntPtr i, out CAPS_SALIDA c, int n);
            [DllImport("winmm.dll")] public static extern int waveOutOpen(out IntPtr h, int i, ref FORMATO f, IntPtr cb, IntPtr u, int modo);
            [DllImport("winmm.dll")] public static extern int waveOutPrepareHeader(IntPtr h, IntPtr c, int n);
            [DllImport("winmm.dll")] public static extern int waveOutWrite(IntPtr h, IntPtr c, int n);
            [DllImport("winmm.dll")] public static extern int waveOutReset(IntPtr h);
            [DllImport("winmm.dll")] public static extern int waveOutUnprepareHeader(IntPtr h, IntPtr c, int n);
            [DllImport("winmm.dll")] public static extern int waveOutClose(IntPtr h);
            [DllImport("winmm.dll")] public static extern int waveInGetNumDevs();
            [DllImport("winmm.dll", CharSet = CharSet.Unicode)] public static extern int waveInGetDevCaps(IntPtr i, out CAPS_ENTRADA c, int n);
            [DllImport("winmm.dll")] public static extern int waveInOpen(out IntPtr h, int i, ref FORMATO f, IntPtr cb, IntPtr u, int modo);
            [DllImport("winmm.dll")] public static extern int waveInPrepareHeader(IntPtr h, IntPtr c, int n);
            [DllImport("winmm.dll")] public static extern int waveInAddBuffer(IntPtr h, IntPtr c, int n);
            [DllImport("winmm.dll")] public static extern int waveInStart(IntPtr h);
            [DllImport("winmm.dll")] public static extern int waveInReset(IntPtr h);
            [DllImport("winmm.dll")] public static extern int waveInUnprepareHeader(IntPtr h, IntPtr c, int n);
            [DllImport("winmm.dll")] public static extern int waveInClose(IntPtr h);
        }
    }
}
