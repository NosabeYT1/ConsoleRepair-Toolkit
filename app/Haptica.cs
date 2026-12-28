// Vibracion del DualSense por lado. Por USB el mando es tambien una salida de audio de cuatro canales:
// el tercero mueve el actuador izquierdo y el cuarto el derecho, con el tono que se les mande.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ConsoleRepairToolkit
{
    enum Pulso { Bien, SinAudio, VolumenBajo }

    static class Haptica
    {
        public const double Grave = 60, Aguda = 170; // Hz: los mismos que usa el mando al imitar el motor grande y el pequeno
        const int Muestras = 48000;
        const double Fuerza = 0.5;

        // ---- Windows Core Audio: solo lo necesario para encontrar la salida y leer su volumen
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerador { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumerador { [PreserveSig] int Listar(int flujo, int estado, out ILista l); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILista { [PreserveSig] int Cuantos(out int n); [PreserveSig] int Uno(int i, out ISalida s); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISalida
        {
            [PreserveSig] int Activar(ref Guid tipo, int contexto, IntPtr nada, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int Propiedades(int modo, out IPropiedades p);
            [PreserveSig] int Id([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropiedades { [PreserveSig] int Cuantas(out int n); [PreserveSig] int Clave(int i, out Clave c); [PreserveSig] int Valor(ref Clave c, out Valor v); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolumen
        {
            void A(IntPtr x); void B(IntPtr x); // sin usar: solo guardan el orden de la interfaz
            [PreserveSig] int Canales(out int n);
            void C(float x, IntPtr y); void D(float x, IntPtr y);
            [PreserveSig] int General(out float db);
            void E(out float x); void F(int n, float x, IntPtr y); void G(int n, float x, IntPtr y);
            [PreserveSig] int Canal(int n, out float db);
            void H(int n, out float x); void I(int x, IntPtr y);
            [PreserveSig] int Mudo(out int si);
        }
        [StructLayout(LayoutKind.Sequential)] struct Clave { public Guid G; public int N; }
        [StructLayout(LayoutKind.Sequential)] struct Valor { public ushort Tipo, x, y, z; public IntPtr A, B; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Valor v);

        // ---- winmm
        [StructLayout(LayoutKind.Sequential)] struct Bloque { public IntPtr Datos; public int Largo, Grabado; public IntPtr Usuario; public int Marcas, Vueltas; public IntPtr Otro, Reservado; }
        [DllImport("winmm.dll")] static extern int waveOutGetNumDevs();
        [DllImport("winmm.dll")] static extern int waveOutMessage(IntPtr id, int m, IntPtr a, IntPtr b);
        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int id, byte[] formato, IntPtr aviso, IntPtr i, int marcas);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr b, int n);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr b, int n);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr b, int n);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

        static T Leer<T>(ISalida s, string g, int n, Func<Valor, T> como)
        {
            IPropiedades p;
            if (s.Propiedades(0, out p) != 0) return default(T);
            var c = new Clave { G = new Guid(g), N = n }; Valor v;
            if (p.Valor(ref c, out v) != 0) return default(T);
            try { return como(v); } finally { PropVariantClear(ref v); }
        }

        // La salida del mando y su volumen por lado (1 = sin atenuar). Con dos mandos iguales no hay forma segura de saber cual es: no elige ninguno.
        static string Buscar(bool edge, out double izq, out double der)
        {
            izq = der = 0;
            string id = null;
            ILista l; int n;
            if (((IEnumerador)new Enumerador()).Listar(0, 1, out l) != 0 || l.Cuantos(out n) != 0) return null;
            for (int i = 0; i < n; i++)
            {
                ISalida s;
                if (l.Uno(i, out s) != 0) continue;
                var nombre = Leer(s, "b3f8fa53-0004-438e-9003-51a46e139bfc", 6, v => v.Tipo == 31 ? Marshal.PtrToStringUni(v.A) : null) ?? ""; // "DualSense Wireless Controller"
                if (!nombre.Contains("DualSense") || nombre.Contains("Edge") != edge) continue;
                if (id != null) return null;
                // Si alguien la dejo en estereo, Windows mezclaria la vibracion con el altavoz del mando.
                if (Leer(s, "f19f064d-082c-4e27-bc73-6882a1bb8e4c", 0, v => v.Tipo == 65 && (int)v.A >= 18 ? Marshal.ReadInt16(v.B, 2) : 0) < 4 || s.Id(out id) != 0) return null;
                var g = typeof(IVolumen).GUID; object o;
                izq = der = 1;
                if (s.Activar(ref g, 23, IntPtr.Zero, out o) != 0) continue;
                var vol = (IVolumen)o; int mudo, canales; float a, b;
                if (vol.Mudo(out mudo) == 0 && mudo != 0) izq = der = 0;
                else if (vol.Canales(out canales) == 0 && canales >= 4 && vol.Canal(2, out a) == 0 && vol.Canal(3, out b) == 0) { izq = Lineal(a); der = Lineal(b); }
                else if (vol.General(out a) == 0) izq = der = Lineal(a);
            }
            return id;
        }

        static double Lineal(float db) { return Math.Pow(10, db / 20); }

        static int Numero(string id)
        {
            var m = Marshal.AllocHGlobal(2048);
            try
            {
                for (int i = 0; i < waveOutGetNumDevs(); i++)
                    if (waveOutMessage((IntPtr)i, 2065, m, (IntPtr)2048) == 0 && Marshal.PtrToStringUni(m) == id) return i; // DRV_QUERYFUNCTIONINSTANCEID
                return -1;
            }
            finally { Marshal.FreeHGlobal(m); }
        }

        // Cuatro canales de 16 bits: el sonido (1 y 2) queda en silencio. Sube y baja en 20 ms para no dar un golpe.
        public static byte[] Onda(double hz, double izq, double der, int ms)
        {
            int n = Muestras / 1000 * ms;
            var b = new byte[n * 8];
            for (int i = 0; i < n; i++)
            {
                double s = 32767 * Math.Min(1, Math.Min(i, n - i) / 960.0) * Math.Sin(2 * Math.PI * hz * i / Muestras);
                short a = (short)(s * izq), c = (short)(s * der);
                b[i * 8 + 4] = (byte)a; b[i * 8 + 5] = (byte)(a >> 8); b[i * 8 + 6] = (byte)c; b[i * 8 + 7] = (byte)(c >> 8);
            }
            return b;
        }

        static byte[] Formato()
        {
            var f = new List<byte>();
            foreach (var x in new[] { 0xFFFE, 4 }) f.AddRange(BitConverter.GetBytes((ushort)x));
            f.AddRange(BitConverter.GetBytes(Muestras)); f.AddRange(BitConverter.GetBytes(Muestras * 8));
            foreach (var x in new[] { 8, 16, 22, 16 }) f.AddRange(BitConverter.GetBytes((ushort)x));
            f.AddRange(BitConverter.GetBytes(0x33)); // dos delante y dos detras
            f.AddRange(new Guid("00000001-0000-0010-8000-00aa00389b71").ToByteArray()); // PCM
            return f.ToArray();
        }

        // Tarda lo que dura el pulso: llamar fuera del hilo de la ventana.
        public static Pulso Sonar(bool edge, double hz, bool izquierdo, bool derecho, int ms)
        {
            double vi, vd;
            string id;
            try { id = Buscar(edge, out vi, out vd); }
            catch (COMException) { return Pulso.SinAudio; }
            int num = id == null ? -1 : Numero(id);
            if (num < 0) return Pulso.SinAudio;
            // Compensa el volumen de Windows para que los dos lados se sientan igual; si esta muy bajo no alcanza y hay que avisar.
            bool bajo = (izquierdo && vi < Fuerza / 2) || (derecho && vd < Fuerza / 2);
            var onda = Onda(hz, izquierdo ? Math.Min(1, Fuerza / Math.Max(vi, 0.01)) : 0, derecho ? Math.Min(1, Fuerza / Math.Max(vd, 0.01)) : 0, ms);
            IntPtr h;
            if (waveOutOpen(out h, num, Formato(), IntPtr.Zero, IntPtr.Zero, 0) != 0) return Pulso.SinAudio;
            int t = Marshal.SizeOf(typeof(Bloque));
            IntPtr datos = Marshal.AllocHGlobal(onda.Length), b = Marshal.AllocHGlobal(t);
            try
            {
                Marshal.Copy(onda, 0, datos, onda.Length);
                Marshal.StructureToPtr(new Bloque { Datos = datos, Largo = onda.Length }, b, false);
                if (waveOutPrepareHeader(h, b, t) != 0 || waveOutWrite(h, b, t) != 0) return Pulso.SinAudio;
                Thread.Sleep(ms + 150); // lo que tarda en salir el final
                return bajo ? Pulso.VolumenBajo : Pulso.Bien;
            }
            finally { waveOutReset(h); waveOutUnprepareHeader(h, b, t); waveOutClose(h); Marshal.FreeHGlobal(b); Marshal.FreeHGlobal(datos); }
        }
    }
}
