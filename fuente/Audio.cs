// Sonido de Windows (Core Audio): volumen, silencio, niveles, programas y salida predeterminada.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NyxSound
{
    public class Aparato
    {
        public string Id, Nombre, Interfaz;
        public bool Captura;
        public bool EsFxSound { get { return Interfaz.IndexOf("FxSound", StringComparison.OrdinalIgnoreCase) >= 0; } }
        public bool EsG435 { get { return Interfaz.IndexOf("G435", StringComparison.OrdinalIgnoreCase) >= 0; } }
    }

    /// <summary>Un programa que está usando el sonido. Puede tener varias sesiones (Discord, los navegadores…).</summary>
    public class Programa
    {
        public string Clave, Nombre;
        public float Volumen;
        public bool Mudo, Activo;
        internal readonly List<Com.ISimpleAudioVolume> Sesiones = new List<Com.ISimpleAudioVolume>();

        public void PonerVolumen(float v)
        {
            Volumen = v;
            Guid g = Guid.Empty;
            foreach (Com.ISimpleAudioVolume s in Sesiones) s.SetMasterVolume(v, ref g);
        }
        public void PonerMudo(bool m)
        {
            Mudo = m;
            Guid g = Guid.Empty;
            foreach (Com.ISimpleAudioVolume s in Sesiones) s.SetMute(m, ref g);
        }
        public void Soltar()
        {
            foreach (Com.ISimpleAudioVolume s in Sesiones) Marshal.ReleaseComObject(s);
            Sesiones.Clear();
        }
    }

    /// <summary>Volumen y niveles de un aparato. Si se desconecta, las llamadas lanzan una excepción y hay que soltarlo.</summary>
    public class Control : IDisposable
    {
        public readonly Aparato Aparato;
        readonly Com.IAudioEndpointVolume v;
        readonly Com.IAudioMeterInformation m;
        readonly int canalesNivel;

        public Control(Aparato a)
        {
            Aparato = a;
            v = (Com.IAudioEndpointVolume)Sonido.Activar(a.Id, typeof(Com.IAudioEndpointVolume));
            m = (Com.IAudioMeterInformation)Sonido.Activar(a.Id, typeof(Com.IAudioMeterInformation));
            Sonido.Ver(m.GetMeteringChannelCount(out canalesNivel));
        }

        public float Volumen
        {
            get { float x; Sonido.Ver(v.GetMasterVolumeLevelScalar(out x)); return x; }
            set { Guid g = Guid.Empty; Sonido.Ver(v.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(1, value)), ref g)); }
        }

        public bool Mudo
        {
            get { bool x; Sonido.Ver(v.GetMute(out x)); return x; }
            set { Guid g = Guid.Empty; Sonido.Ver(v.SetMute(value, ref g)); }
        }

        /// <summary>Nivel que suena ahora mismo en cada lado, de 0 a 1.</summary>
        public void Nivel(out float izq, out float der)
        {
            float[] p = new float[Math.Max(1, canalesNivel)];
            Sonido.Ver(m.GetChannelsPeakValues(p.Length, p));
            izq = p[0]; der = p.Length > 1 ? p[1] : p[0];
        }

        public void Dispose() { Marshal.ReleaseComObject(v); Marshal.ReleaseComObject(m); }
    }

    /// <summary>Cuentas sin aparatos, para poder probarlas aparte.</summary>
    public static class Cuentas
    {
        /// <summary>El oído no es lineal: de -48 dB a 0 dB pasa a 0..1.</summary>
        public static double Visible(double pico)
        {
            return pico <= 0.004 ? 0 : Math.Max(0, Math.Min(1, 1 + Math.Log10(pico) * 20 / 48));
        }
    }

    public static class Sonido
    {
        internal static void Ver(int hr) { Marshal.ThrowExceptionForHR(hr); }

        static T Con<T>(Func<Com.IMMDeviceEnumerator, T> hacer)
        {
            Com.IMMDeviceEnumerator en = (Com.IMMDeviceEnumerator)new Com.MMDeviceEnumerator();
            try { return hacer(en); }
            finally { Marshal.ReleaseComObject(en); }
        }

        public static List<Aparato> Lista(bool captura)
        {
            return Con<List<Aparato>>(delegate(Com.IMMDeviceEnumerator en)
            {
                List<Aparato> l = new List<Aparato>();
                Com.IMMDeviceCollection c;
                Ver(en.EnumAudioEndpoints(captura ? 1 : 0, 1, out c));
                try
                {
                    int n;
                    Ver(c.GetCount(out n));
                    for (int i = 0; i < n; i++)
                    {
                        Com.IMMDevice d;
                        if (c.Item(i, out d) != 0) continue;
                        try { l.Add(Leer(d, captura)); }
                        catch (COMException e) { Debug.WriteLine(e); } // se desconectó a mitad de la lista
                        finally { Marshal.ReleaseComObject(d); }
                    }
                }
                finally { Marshal.ReleaseComObject(c); }
                return l;
            });
        }

        static Aparato Leer(Com.IMMDevice d, bool captura)
        {
            Aparato a = new Aparato();
            a.Captura = captura;
            Ver(d.GetId(out a.Id));
            Com.IPropertyStore p;
            Ver(d.OpenPropertyStore(0, out p));
            try
            {
                a.Nombre = Propiedad(p, "a45c254e-df1c-4efd-8020-67d146a850e0", 2);
                a.Interfaz = Propiedad(p, "b3f8fa53-0004-438e-9003-51a46e139bfc", 6);
            }
            finally { Marshal.ReleaseComObject(p); }
            return a;
        }

        static string Propiedad(Com.IPropertyStore p, string fmt, int pid)
        {
            Com.PROPERTYKEY k = new Com.PROPERTYKEY(); k.fmt = new Guid(fmt); k.pid = pid;
            Com.PROPVARIANT v;
            if (p.GetValue(ref k, out v) != 0) return "";
            string s = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "";
            Com.PropVariantClear(ref v);
            return s ?? "";
        }

        /// <summary>null si no hay ninguno.</summary>
        public static string Predeterminado(bool captura)
        {
            return Con<string>(delegate(Com.IMMDeviceEnumerator en)
            {
                Com.IMMDevice d;
                if (en.GetDefaultAudioEndpoint(captura ? 1 : 0, 1, out d) != 0) return null;
                string id;
                try { Ver(d.GetId(out id)); }
                finally { Marshal.ReleaseComObject(d); }
                return id;
            });
        }

        /// <summary>Lo mismo que elegirlo en el altavoz de la barra de tareas.</summary>
        public static void PonerPredeterminado(string id)
        {
            Com.IPolicyConfig p = (Com.IPolicyConfig)new Com.PolicyConfigClient();
            try { for (int rol = 0; rol < 3; rol++) Ver(p.SetDefaultEndpoint(id, rol)); }
            finally { Marshal.ReleaseComObject(p); }
        }

        internal static object Activar(string id, Type que)
        {
            return Con<object>(delegate(Com.IMMDeviceEnumerator en)
            {
                Com.IMMDevice d;
                Ver(en.GetDevice(id, out d));
                try
                {
                    Guid g = que.GUID;
                    object o;
                    Ver(d.Activate(ref g, 23, IntPtr.Zero, out o));
                    return o;
                }
                finally { Marshal.ReleaseComObject(d); }
            });
        }

        delegate void AlVer(Com.IAudioSessionControl2 c, int estado);

        static void Recorrer(string id, AlVer hacer)
        {
            Com.IAudioSessionManager2 m = (Com.IAudioSessionManager2)Activar(id, typeof(Com.IAudioSessionManager2));
            Com.IAudioSessionEnumerator e = null;
            try
            {
                Ver(m.GetSessionEnumerator(out e));
                int n;
                Ver(e.GetCount(out n));
                for (int i = 0; i < n; i++)
                {
                    Com.IAudioSessionControl2 c;
                    if (e.GetSession(i, out c) != 0) continue;
                    int estado;
                    if (c.GetState(out estado) == 0 && estado != 2) hacer(c, estado); // 2 = el programa ya se cerró
                    else Marshal.ReleaseComObject(c);
                }
            }
            finally
            {
                if (e != null) Marshal.ReleaseComObject(e);
                Marshal.ReleaseComObject(m);
            }
        }

        /// <summary>true si algún programa tiene abierto el aparato (por ejemplo, una llamada con el micro).</summary>
        public static bool EnUso(string id)
        {
            bool uso = false;
            Recorrer(id, delegate(Com.IAudioSessionControl2 c, int estado) { uso |= estado == 1; Marshal.ReleaseComObject(c); });
            return uso;
        }

        public static List<Programa> Programas()
        {
            Dictionary<string, Programa> d = new Dictionary<string, Programa>();
            conocidos = vistos; vistos = new Dictionary<int, string[]>(); // los que ya no suenan se olvidan: Windows reutiliza sus números
            foreach (Aparato a in Lista(false))
            {
                try
                {
                    Recorrer(a.Id, delegate(Com.IAudioSessionControl2 c, int estado)
                    {
                        // El mismo objeto da las dos interfaces: se suelta en Programa.Soltar o aquí si no interesa.
                        string clave, nombre;
                        if (!Identificar(c, out clave, out nombre)) { Marshal.ReleaseComObject(c); return; }
                        Programa p;
                        if (!d.TryGetValue(clave, out p)) { p = new Programa(); p.Clave = clave; p.Nombre = nombre; d[clave] = p; }
                        Com.ISimpleAudioVolume v = (Com.ISimpleAudioVolume)c;
                        float x; bool m;
                        if (v.GetMasterVolume(out x) == 0 && (p.Sesiones.Count == 0 || estado == 1)) p.Volumen = x;
                        if (v.GetMute(out m) == 0) p.Mudo = p.Sesiones.Count == 0 ? m : p.Mudo && m;
                        p.Activo |= estado == 1;
                        p.Sesiones.Add(v);
                    });
                }
                catch (COMException e) { Debug.WriteLine(e); }
            }
            List<Programa> l = new List<Programa>(d.Values);
            l.Sort(delegate(Programa x, Programa y) { int k = y.Activo.CompareTo(x.Activo); return k != 0 ? k : string.Compare(x.Nombre, y.Nombre, StringComparison.CurrentCultureIgnoreCase); });
            return l;
        }

        // Preguntar a Windows por un proceso cuesta unos 10 ms: se recuerda mientras siga teniendo sonido. Solo lo usa el hilo de la ventana.
        static Dictionary<int, string[]> conocidos = new Dictionary<int, string[]>();
        static Dictionary<int, string[]> vistos = new Dictionary<int, string[]>();

        static bool Identificar(Com.IAudioSessionControl2 c, out string clave, out string nombre)
        {
            clave = nombre = null;
            if (c.IsSystemSoundsSession() == 0) { clave = "*"; nombre = "Sonidos de Windows"; return true; }
            int pid;
            if (c.GetProcessId(out pid) < 0 || pid == 0) return false;
            string[] ya;
            if (!vistos.TryGetValue(pid, out ya) && conocidos.TryGetValue(pid, out ya)) vistos[pid] = ya;
            if (ya != null) { clave = ya[0]; nombre = ya[1]; return nombre != null; }
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    clave = p.ProcessName.ToLowerInvariant();
                    if (clave == "fxsound" || clave == "nyxsound") { vistos[pid] = new string[] { clave, null }; return false; } // FxSound solo reenvía lo de los demás
                    nombre = p.ProcessName;
                    try { string s = p.MainModule.FileVersionInfo.FileDescription; if (!string.IsNullOrWhiteSpace(s) && s.Length <= 26) nombre = s.Trim(); }
                    catch (Exception) { } // los juegos protegidos no dejan mirar su archivo: queda el nombre del proceso
                    nombre = char.ToUpper(nombre[0]) + nombre.Substring(1);
                    vistos[pid] = new string[] { clave, nombre };
                }
                return true;
            }
            catch (Exception) { return false; } // se cerró justo ahora
        }
    }

    public static class Com
    {
        [StructLayout(LayoutKind.Sequential)] public struct PROPERTYKEY { public Guid fmt; public int pid; }
        [StructLayout(LayoutKind.Sequential)] public struct PROPVARIANT { public short vt, r1, r2, r3; public IntPtr p, q; }
        [DllImport("ole32.dll")] public static extern int PropVariantClear(ref PROPVARIANT v);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] public class MMDeviceEnumerator { }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] public class PolicyConfigClient { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flujo, int estado, out IMMDeviceCollection c);
            [PreserveSig] int GetDefaultAudioEndpoint(int flujo, int rol, out IMMDevice d);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int Item(int i, out IMMDevice d);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int acceso, out IPropertyStore p);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int GetAt(int i, out PROPERTYKEY k);
            [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioEndpointVolume
        {
            void NoUsado1(); void NoUsado2();
            void NoUsado3(); void NoUsado4();
            [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid contexto);
            void NoUsado6();
            [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            void NoUsado8(); void NoUsado9(); void NoUsado10(); void NoUsado11();
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid contexto);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float p);
            [PreserveSig] int GetMeteringChannelCount(out int n);
            [PreserveSig] int GetChannelsPeakValues(int n, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] p);
        }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionManager2
        {
            void NoUsado1(); void NoUsado2();
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
        }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int GetSession(int i, out IAudioSessionControl2 c);
        }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int e);
            void NoUsado2(); void NoUsado3(); void NoUsado4(); void NoUsado5(); void NoUsado6(); void NoUsado7(); void NoUsado8(); void NoUsado9(); void NoUsado10(); void NoUsado11();
            [PreserveSig] int GetProcessId(out int pid);
            [PreserveSig] int IsSystemSoundsSession(); // 0 = sí, 1 = no
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float v, ref Guid contexto);
            [PreserveSig] int GetMasterVolume(out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid contexto);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPolicyConfig
        {
            void NoUsado1(); void NoUsado2(); void NoUsado3(); void NoUsado4(); void NoUsado5(); void NoUsado6(); void NoUsado7(); void NoUsado8(); void NoUsado9(); void NoUsado10();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int rol);
        }
    }
}
