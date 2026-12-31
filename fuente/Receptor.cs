// Batería de los Logitech G435 a través de su receptor USB (046D:0ACB).
// Protocolo descubierto por endes y documentado por deddroid/logitech-g435-battery (MIT, ver LICENCIAS.txt).
//
// Mientras se pregunta, el receptor corta el sonido y el micro (unas seis décimas): por eso se hace poco y
// nunca a escondidas. Solo se mandan consultas (¿encendidos?, batería) y la elección de ruta, que se pierde al
// desenchufar. Aquí no debe añadirse ninguna orden de firmware, memoria (OTA, flash, NVDS) ni GET_RSSI: pueden
// estropear o colgar el receptor. Tampoco debe pedirse la batería como primera orden: lo deja mudo.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NyxSound
{
    public enum Lectura { Bien, Apagados, SinReceptor, SinRespuesta }

    /// <summary>Montaje e interpretación de mensajes. Sin aparatos, para poder probarlo aparte.</summary>
    public static class Protocolo
    {
        public const byte Informe = 6;
        public static readonly byte[] Entrar = { Informe, 0x01, 0x03 }, Salir = { Informe, 0x08, 0x03 };

        /// <summary>06 04 03, largo en 16 bits y la orden «PA»: 50 41, categoría, número, largo y datos.</summary>
        public static byte[] Orden(byte categoria, byte numero, byte largo, params byte[] datos)
        {
            byte[] m = new byte[10 + datos.Length];
            m[0] = Informe; m[1] = 0x04; m[2] = 0x03; m[3] = (byte)(5 + datos.Length);
            m[5] = 0x50; m[6] = 0x41; m[7] = categoria; m[8] = numero; m[9] = largo;
            Array.Copy(datos, 0, m, 10, datos.Length);
            return m;
        }

        public static bool Vacio(byte[] r) { return r[1] == 0xFF; }

        /// <summary>02 00 E3 y 0 o 1. Devuelve -1 si la respuesta es de otra cosa.</summary>
        public static int Encendidos(byte[] r)
        {
            for (int i = 0; i + 4 <= r.Length; i++)
                if (r[i] == 0x02 && r[i + 1] == 0 && r[i + 2] == 0xE3) return r[i + 3];
            return -1;
        }

        /// <summary>07 00 06, número con el bit alto, 00 y los milivoltios. Devuelve -1 si la respuesta es de otra cosa.</summary>
        public static int Milivoltios(byte[] r)
        {
            for (int i = 0; i + 7 <= r.Length; i++)
                if (r[i] == 0x07 && r[i + 1] == 0 && r[i + 2] == 0x06 && (r[i + 3] & 0x80) != 0 && r[i + 4] == 0) return r[i + 5] | (r[i + 6] << 8);
            return -1;
        }

        /// <summary>Con la ruta equivocada el receptor contesta él mismo un número sin sentido (105, 210…).</summary>
        public static bool Creible(int mv) { return mv >= 2500 && mv <= 4600; }

        static readonly int[] Mv = { 3400, 3500, 3550, 3600, 3650, 3700, 3750, 3800, 3850, 3900, 3950, 4000, 4050, 4100, 4150, 4200 };
        static readonly int[] Pc = { 0, 5, 10, 15, 25, 35, 45, 55, 62, 70, 75, 80, 85, 90, 95, 100 };

        /// <summary>Carga aproximada según el voltaje en reposo.</summary>
        public static int Porcentaje(int mv)
        {
            if (mv <= Mv[0]) return 0;
            for (int i = 1; i < Mv.Length; i++)
                if (mv <= Mv[i]) return (int)Math.Round(Pc[i - 1] + (mv - Mv[i - 1]) * (double)(Pc[i] - Pc[i - 1]) / (Mv[i] - Mv[i - 1]));
            return 100;
        }
    }

    public class Receptor : IDisposable
    {
        const int LargoSalida = 515, LargoRespuesta = 64;
        SafeFileHandle consulta;
        FileStream canal;
        IAsyncResult pendiente;
        readonly byte[] entrada = new byte[64];
        byte numero = 1;

        public static bool Presente() { return Ruta() != null; }

        /// <summary>Tarda menos de un segundo; con el receptor atascado, unos cinco. No llamar desde la ventana.</summary>
        public static Lectura Leer(out int mv)
        {
            mv = -1;
            string ruta = Ruta();
            if (ruta == null) return Lectura.SinReceptor;
            try { using (Receptor r = new Receptor(ruta)) return r.Preguntar(out mv); }
            catch (IOException e) { Debug.WriteLine(e); return Lectura.SinRespuesta; }
        }

        Receptor(string ruta)
        {
            // Dos accesos: las respuestas se piden por uno síncrono mientras el otro espera los avisos.
            consulta = N.CreateFile(ruta, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (consulta.IsInvalid) throw new IOException("No se pudo abrir el receptor.");
            SafeFileHandle s = N.CreateFile(ruta, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (s.IsInvalid) { consulta.Dispose(); throw new IOException("No se pudo abrir el receptor."); }
            canal = new FileStream(s, FileAccess.ReadWrite, 1, true);
        }

        public void Dispose() { canal.Dispose(); consulta.Dispose(); }

        Lectura Preguntar(out int mv)
        {
            mv = -1;
            try
            {
                if (!Mandar(Protocolo.Entrar)) return Lectura.SinRespuesta;
                byte[] r;
                for (int i = 0; i < 16 && (r = Respuesta()) != null && !Protocolo.Vacio(r); i++) { } // restos de otra vez
                int encendidos = Pedir(Protocolo.Encendidos, 0x0E, 1, 0xE3);
                if (encendidos == 0) return Lectura.Apagados;
                if (encendidos < 0) return Lectura.SinRespuesta; // sin esta respuesta no se pide la batería
                mv = Pedir(Protocolo.Milivoltios, 0x06, 1, 0x00, 0x31);
                if (Protocolo.Creible(mv)) return Lectura.Bien;
                // Recién enchufado, el receptor contesta por su cuenta: hay que decirle que pase la pregunta a los audífonos.
                Pedir(delegate { return 0; }, 0x0E, 2, 0xE1, 0x01);
                mv = Pedir(Protocolo.Milivoltios, 0x06, 1, 0x00, 0x31);
                return Protocolo.Creible(mv) ? Lectura.Bien : Lectura.SinRespuesta;
            }
            finally
            {
                // Pase lo que pase hay que salir: hasta entonces no vuelve el sonido.
                bool fuera = false;
                for (int i = 0; i < 3 && !fuera; i++)
                    try { fuera = Mandar(Protocolo.Salir); } catch (IOException e) { Debug.WriteLine(e); }
            }
        }

        int Pedir(Func<byte[], int> entender, byte categoria, byte largo, params byte[] datos)
        {
            byte[] m = Protocolo.Orden(categoria, numero, largo, datos);
            numero = (byte)(numero % 127 + 1);
            if (!Mandar(m)) return -1;
            Stopwatch t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < 1500)
            {
                byte[] r = Respuesta();
                if (r == null) return -1;
                if (Protocolo.Vacio(r)) { Thread.Sleep(30); continue; }
                int v = entender(r);
                if (v >= 0) return v;
            }
            return -1;
        }

        byte[] Respuesta()
        {
            byte[] b = new byte[LargoRespuesta];
            b[0] = Protocolo.Informe;
            return N.HidD_GetFeature(consulta, b, b.Length) ? b : null;
        }

        /// <summary>Manda un mensaje y espera el visto bueno (06 5A, o 06 FE si ya estaba dentro).</summary>
        bool Mandar(byte[] m)
        {
            Aviso(0); // lo que llegara antes no es la contestación a este mensaje
            byte[] b = new byte[LargoSalida];
            Array.Copy(m, b, m.Length);
            canal.Write(b, 0, b.Length);
            canal.Flush();
            Stopwatch t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < 800)
                if (Aviso(100)) return true;
            return false;
        }

        bool Aviso(int espera)
        {
            if (pendiente == null) pendiente = canal.BeginRead(entrada, 0, 8, null, null);
            if (!pendiente.AsyncWaitHandle.WaitOne(espera)) return false;
            int n = canal.EndRead(pendiente);
            pendiente = null;
            return n >= 2 && entrada[0] == Protocolo.Informe && (entrada[1] == 0x5A || entrada[1] == 0xFE); // las teclas de volumen usan otro número
        }

        static string Ruta()
        {
            Guid g;
            N.HidD_GetHidGuid(out g);
            IntPtr set = N.SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) return null;
            try
            {
                N.SP_INTERFACE d = new N.SP_INTERFACE();
                d.cbSize = Marshal.SizeOf(typeof(N.SP_INTERFACE));
                for (int i = 0; N.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    int tam;
                    N.SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out tam, IntPtr.Zero);
                    if (tam <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(tam);
                    string ruta = null;
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (N.SetupDiGetDeviceInterfaceDetail(set, ref d, buf, tam, out tam, IntPtr.Zero)) ruta = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                    if (ruta != null && ruta.ToLowerInvariant().Contains("vid_046d&pid_0acb") && EsElCanal(ruta)) return ruta;
                }
            }
            finally { N.SetupDiDestroyDeviceInfoList(set); }
            return null;
        }

        static bool EsElCanal(string ruta)
        {
            using (SafeFileHandle s = N.CreateFile(ruta, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                IntPtr pp;
                if (s.IsInvalid || !N.HidD_GetPreparsedData(s, out pp)) return false;
                N.HIDP_CAPS c;
                int r = N.HidP_GetCaps(pp, out c);
                N.HidD_FreePreparsedData(pp);
                return r == 0x00110000 && c.UsagePage == 0xFFC0 && c.OutputReportByteLength == LargoSalida && c.FeatureReportByteLength == LargoRespuesta;
            }
        }

        static class N
        {
            [StructLayout(LayoutKind.Sequential)] public struct SP_INTERFACE { public int cbSize; public Guid g; public int flags; public IntPtr r; }
            [StructLayout(LayoutKind.Sequential)]
            public struct HIDP_CAPS
            {
                public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
                [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] resto;
            }
            [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
            [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
            [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
            [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, out HIDP_CAPS c);
            [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr SetupDiGetClassDevs(ref Guid g, string e, IntPtr w, int f);
            [DllImport("setupapi.dll", SetLastError = true)] public static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr i, ref Guid g, int n, ref SP_INTERFACE d);
            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_INTERFACE d, IntPtr b, int n, out int r, IntPtr i);
            [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern SafeFileHandle CreateFile(string n, uint a, int s, IntPtr sa, int c, uint f, IntPtr t);
        }
    }
}
