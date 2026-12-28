// Lectura de mandos (XInput para Xbox, HID para PlayStation) y calibracion de los sticks de Sony.
// Las ordenes de calibracion salen de dualshock-tools (MIT, the_al): https://github.com/dualshock-tools/dualshock-tools.github.io
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace ConsoleRepairToolkit
{
    [Flags]
    enum Tecla
    {
        Ninguno = 0, Arriba = 1, Derecha = 2, Abajo = 4, Izquierda = 8, Sur = 16, Este = 32, Oeste = 64, Norte = 128,
        L1 = 256, R1 = 512, L2 = 1024, R2 = 2048, Menu1 = 4096, Menu2 = 8192, L3 = 16384, R3 = 32768,
        Inicio = 65536, Tactil = 131072, Mudo = 262144, FnI = 524288, FnD = 1048576, PalaI = 2097152, PalaD = 4194304
    }

    // Sticks de -1 a 1, con Y positiva hacia abajo; gatillos de 0 a 1.
    struct EstadoMando { public double LX, LY, RX, RY, L2, R2; public Tecla Botones; public int? Bateria; }

    // Lo que se va aprendiendo de un stick mientras se mueve.
    class Palanca
    {
        struct Muestra { public double X, Y; public long Ms; }

        public const int Sectores = 48;
        readonly double[] radio = new double[Sectores];
        readonly Queue<Muestra> ventana = new Queue<Muestra>(); // cerca del ultimo segundo
        long revisado;
        public double X, Y;
        public double Centro, ReposoX, ReposoY; // con el stick suelto: mayor distancia al centro y posicion media
        public double Desvio;                   // distancia al centro la ultima vez que quedo suelto
        // Con el stick suelto, en la ultima medida: variacion pico a pico y desviacion estandar.
        public double Ruido, Sigma;
        public bool Quieto;                     // no se mueve ahora mismo, este donde este
        public bool Medido;                     // ya se pudo medir suelto
        public double Izquierda, Derecha, Arriba, Abajo; // lo mas lejos que llego en cada eje

        public double[] Radio { get { return (double[])radio.Clone(); } }

        public void Mover(double x, double y, long ms)
        {
            X = x; Y = y;
            double d = Math.Sqrt(x * x + y * y);
            int i = ((int)Math.Round(Math.Atan2(y, x) * Sectores / (2 * Math.PI)) + Sectores) % Sectores;
            if (d > radio[i]) radio[i] = d;
            Izquierda = Math.Max(Izquierda, -x); Derecha = Math.Max(Derecha, x); Arriba = Math.Max(Arriba, -y); Abajo = Math.Max(Abajo, y);
            ventana.Enqueue(new Muestra { X = x, Y = y, Ms = ms });
            while (ventana.Count > 2 && ms - ventana.ElementAt(1).Ms >= 800) ventana.Dequeue();
            if (ms - revisado >= 50) { revisado = ms; Reposo(ms); }
        }

        // Suelto = cerca del centro, sin saltos grandes y sin desplazarse. Los ultimos 200 ms solo sirven para
        // confirmarlo: asi el momento en que se empieza a mover no se toma por ruido.
        void Reposo(long ms)
        {
            var v = ventana.ToArray();
            if (v.Length < 2 || ms - v[0].Ms < 600) return;
            Quieto = Rango(v, m => m.X) <= 0.12 && Rango(v, m => m.Y) <= 0.12;
            if (!Quieto) return;
            var a = v.Take(v.Length / 2).ToArray(); var b = v.Skip(v.Length / 2).ToArray();
            Quieto = Math.Abs(a.Average(m => m.X) - b.Average(m => m.X)) <= 0.012 && Math.Abs(a.Average(m => m.Y) - b.Average(m => m.Y)) <= 0.012;
            if (!Quieto || v.Any(m => m.X * m.X + m.Y * m.Y >= 0.16)) return;
            v = v.Where(m => ms - m.Ms >= 200).ToArray();
            ReposoX = v.Average(m => m.X); ReposoY = v.Average(m => m.Y);
            Desvio = Math.Sqrt(ReposoX * ReposoX + ReposoY * ReposoY);
            Centro = Math.Max(Centro, Desvio);
            Ruido = Math.Max(Rango(v, m => m.X), Rango(v, m => m.Y));
            Sigma = Math.Sqrt(Math.Max(v.Average(m => (m.X - ReposoX) * (m.X - ReposoX)), v.Average(m => (m.Y - ReposoY) * (m.Y - ReposoY))));
            Medido = true;
        }

        static double Rango(Muestra[] v, Func<Muestra, double> eje) { return v.Max(eje) - v.Min(eje); }

        // Porcentaje que taparia la desviacion y el ruido medidos.
        public int ZonaMuerta { get { return (int)Math.Ceiling((Centro + Ruido / 2) * 100 - 1e-9); } }

        public void Reiniciar() { ReiniciarGiro(); ventana.Clear(); revisado = 0; Medido = Quieto = false; Centro = Desvio = ReposoX = ReposoY = Ruido = Sigma = 0; }
        public void ReiniciarGiro() { Array.Clear(radio, 0, Sectores); Izquierda = Derecha = Arriba = Abajo = 0; }

        // Parte del borde ya recorrida, de 0 a 1.
        public double Recorrido { get { return radio.Count(r => r > 0.7) / (double)Sectores; } }
        public bool Completo { get { return Recorrido >= 0.95; } }

        // Desviacion media (RMS) respecto a un circulo perfecto de radio 1, en porcentaje.
        public double Error
        {
            get
            {
                var v = radio.Where(r => r > 0.2).ToArray();
                return v.Length == 0 ? 0 : Math.Sqrt(v.Sum(r => (r - 1) * (r - 1)) / v.Length) * 100;
            }
        }

        // Lados (0 derecha, 1 abajo, 2 izquierda, 3 arriba) donde el stick no llega al borde.
        public List<int> LadosCortos()
        {
            return Enumerable.Range(0, 4).Where(l => Enumerable.Range(-1, 3).Average(k => radio[(l * 12 + k + Sectores) % Sectores]) < 0.9).ToList();
        }
    }

    abstract class Mando : IDisposable
    {
        readonly object candado = new object();
        readonly System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();
        public readonly Palanca Izq = new Palanca(), Der = new Palanca();
        EstadoMando actual;
        Tecla vistos;
        double maxL2, maxR2;
        volatile bool perdido;
        long previo = -1, tramo;
        int cuenta;
        public int PorSegundo, Pausa; // lecturas por segundo y mayor espera entre dos, en ms

        public string Nombre;
        public int Pid;
        public bool Sony, Usb;
        public bool Perdido { get { return perdido; } protected set { perdido = value; } }
        public virtual Tecla Tiene { get { return (Tecla)0xFFFF; } }
        public virtual ICanalHid Canal { get { return null; } }      // solo si se puede calibrar
        public virtual bool DualSense { get { return false; } }
        public virtual bool PuedeVibrar { get { return false; } }
        public virtual void Vibrar(bool grande, bool pequeno) { } // grande: el izquierdo, grave; pequeno: el derecho, agudo
        // El DualSense no tiene motor grande y pequeno, sino dos actuadores iguales: cada lado puede hacer las dos vibraciones.
        public virtual bool PorLado { get { return false; } }
        public virtual Pulso Pulsar(bool grande, bool izquierdo, bool derecho, int ms) { return Pulso.SinAudio; } // tarda lo que dura
        public abstract void Dispose();

        protected void Llego(EstadoMando e) { Llego(e, reloj.ElapsedMilliseconds); }
        protected void Llego(EstadoMando e, long ms)
        {
            lock (candado)
            {
                if (previo < 0) tramo = ms; else { cuenta++; Pausa = Math.Max(Pausa, (int)(ms - previo)); }
                previo = ms;
                if (ms - tramo >= 1000) { PorSegundo = (int)Math.Round(cuenta * 1000.0 / (ms - tramo)); cuenta = 0; tramo = ms; }
                actual = e; vistos |= e.Botones;
                maxL2 = Math.Max(maxL2, e.L2); maxR2 = Math.Max(maxR2, e.R2);
                Izq.Mover(e.LX, e.LY, ms); Der.Mover(e.RX, e.RY, ms);
            }
        }

        // Todo lo que lee la pantalla pasa por aqui: los datos llegan desde otro hilo.
        public void Leer(Action<EstadoMando, Tecla, double, double> ver) { lock (candado) ver(actual, vistos, maxL2, maxR2); }
        public void Reiniciar() { lock (candado) { vistos = 0; maxL2 = maxR2 = 0; Pausa = 0; Izq.Reiniciar(); Der.Reiniciar(); } }
    }

    class InfoMando { public string Id, Nombre; public bool Cable; public Func<Mando> Abrir; } // Cable: de PlayStation y por USB, el unico que se puede calibrar

    static class Mandos
    {
        // Puede tardar unas decimas: llamar fuera del hilo de la ventana.
        public static List<InfoMando> Buscar()
        {
            var r = new List<InfoMando>();
            for (int i = 0; i < 4; i++)
            {
                int n = i;
                if (MandoXbox.Conectado(n)) r.Add(new InfoMando { Id = "x" + n, Nombre = "Xbox " + (n + 1), Abrir = () => new MandoXbox(n) });
            }
            foreach (var h in Hid.Buscar(0x054C)) { var d = h; r.Add(new InfoMando { Id = d.Ruta, Nombre = MandoSony.NombreDe(d.Pid), Cable = !d.PorBluetooth, Abrir = () => new MandoSony(d) }); }
            return r;
        }
    }

    // ---------------------------------------------------------------- Xbox
    class MandoXbox : Mando
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Pad { public uint Paquete; public ushort Botones; public byte L2, R2; public short LX, LY, RX, RY; }
        [StructLayout(LayoutKind.Sequential)]
        struct Motor { public ushort Izq, Der; }
        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int i, out Pad p);
        [DllImport("xinput1_4.dll")] static extern int XInputSetState(int i, ref Motor m);

        readonly int indice;
        volatile bool cerrar;

        public static bool Conectado(int i) { Pad p; return XInputGetState(i, out p) == 0; }

        public MandoXbox(int i)
        {
            indice = i; Nombre = "Xbox " + (i + 1);
            new Thread(Bucle) { IsBackground = true, Name = "mando" }.Start();
        }

        void Bucle()
        {
            while (!cerrar)
            {
                Pad p;
                if (XInputGetState(indice, out p) != 0) { Perdido = true; return; }
                Llego(Interpretar(p.Botones, p.L2, p.R2, p.LX, p.LY, p.RX, p.RY));
                Thread.Sleep(4);
            }
        }

        static double Eje(short v) { return Math.Max(-1, v / 32767.0); }

        public static EstadoMando Interpretar(ushort b, byte l2, byte r2, short lx, short ly, short rx, short ry)
        {
            // Bits de XINPUT_GAMEPAD, del 0 al 15.
            var orden = new[] { Tecla.Arriba, Tecla.Abajo, Tecla.Izquierda, Tecla.Derecha, Tecla.Menu2, Tecla.Menu1, Tecla.L3, Tecla.R3,
                Tecla.L1, Tecla.R1, Tecla.Ninguno, Tecla.Ninguno, Tecla.Sur, Tecla.Este, Tecla.Oeste, Tecla.Norte };
            var e = new EstadoMando { LX = Eje(lx), LY = -Eje(ly), RX = Eje(rx), RY = -Eje(ry), L2 = l2 / 255.0, R2 = r2 / 255.0 };
            for (int i = 0; i < 16; i++) if ((b >> i & 1) != 0) e.Botones |= orden[i];
            if (l2 > 30) e.Botones |= Tecla.L2;
            if (r2 > 30) e.Botones |= Tecla.R2;
            return e;
        }

        public override bool PuedeVibrar { get { return true; } }
        public override void Vibrar(bool grande, bool pequeno) { var m = new Motor { Izq = (ushort)(grande ? 40000 : 0), Der = (ushort)(pequeno ? 40000 : 0) }; XInputSetState(indice, ref m); }
        public override void Dispose() { cerrar = true; Vibrar(false, false); }
    }

    // ---------------------------------------------------------------- PlayStation
    interface ICanalHid
    {
        void Escribir(byte id, params byte[] datos);
        byte[] Leer(byte id); // el primer byte es el id
    }

    class MandoSony : Mando
    {
        readonly Hid hid;
        readonly bool ds5, edge;
        volatile bool cerrar, vibro;

        public static string NombreDe(int pid) { return pid == 0x0CE6 ? "DualSense" : pid == 0x0DF2 ? "DualSense Edge" : "DualShock 4"; }

        public MandoSony(InfoHid d)
        {
            Nombre = NombreDe(d.Pid); Pid = d.Pid; Sony = true; edge = d.Pid == 0x0DF2; ds5 = edge || d.Pid == 0x0CE6;
            hid = new Hid(d); Usb = hid.LargoEntrada == 64;
            // Por Bluetooth el mando manda datos reducidos hasta que se lee su informe de calibracion de movimiento.
            if (!Usb) try { hid.Leer((byte)(ds5 ? 0x05 : 0x02)); } catch (IOException) { }
            new Thread(Bucle) { IsBackground = true, Name = "mando" }.Start();
        }

        void Bucle()
        {
            try
            {
                while (!cerrar)
                {
                    EstadoMando e;
                    var d = hid.LeerEntrada();
                    if (Interpretar(d, ds5, Usb, out e)) Llego(e);
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (OperationCanceledException) { }
            if (!cerrar) Perdido = true;
        }

        public static bool Interpretar(byte[] d, bool ds5, bool usb, out EstadoMando e)
        {
            e = new EstadoMando();
            int o; bool completo = usb;
            if (d.Length < 10) return false;
            if (d[0] == 0x01) o = 1;
            else if (d[0] == 0x31 && ds5 && !usb) { o = 2; completo = true; }
            else if (d[0] == 0x11 && !ds5 && !usb) { o = 3; completo = true; }
            else return false;
            bool nuevo = ds5 && completo; // el DualSense completo cambia de sitio gatillos y botones
            if (d.Length < o + 10) return false;
            e.LX = Eje(d[o]); e.LY = Eje(d[o + 1]); e.RX = Eje(d[o + 2]); e.RY = Eje(d[o + 3]);
            e.L2 = d[o + (nuevo ? 4 : 7)] / 255.0; e.R2 = d[o + (nuevo ? 5 : 8)] / 255.0;
            int b = o + (nuevo ? 7 : 4);
            var cruz = new[] { Tecla.Arriba, Tecla.Arriba | Tecla.Derecha, Tecla.Derecha, Tecla.Derecha | Tecla.Abajo, Tecla.Abajo, Tecla.Abajo | Tecla.Izquierda, Tecla.Izquierda, Tecla.Izquierda | Tecla.Arriba };
            if ((d[b] & 15) < 8) e.Botones |= cruz[d[b] & 15];
            Bits(d[b] >> 4, ref e, Tecla.Oeste, Tecla.Sur, Tecla.Este, Tecla.Norte);
            Bits(d[b + 1], ref e, Tecla.L1, Tecla.R1, Tecla.L2, Tecla.R2, Tecla.Menu1, Tecla.Menu2, Tecla.L3, Tecla.R3);
            Bits(d[b + 2], ref e, Tecla.Inicio, Tecla.Tactil);
            if (nuevo) Bits(d[b + 2] >> 2, ref e, Tecla.Mudo, Tecla.Ninguno, Tecla.FnI, Tecla.FnD, Tecla.PalaI, Tecla.PalaD);
            int carga = o + (ds5 ? 52 : 29);
            if (completo && d.Length > carga) e.Bateria = Math.Min((d[carga] & 15) * 10 + 5, 100);
            return true;
        }

        static double Eje(byte v) { return (v - 127.5) / 127.5; }
        static void Bits(int v, ref EstadoMando e, params Tecla[] b) { for (int i = 0; i < b.Length; i++) if ((v >> i & 1) != 0) e.Botones |= b[i]; }

        public override Tecla Tiene
        {
            get
            {
                var t = (Tecla)0xFFFF | Tecla.Inicio | Tecla.Tactil;
                if (ds5) t |= Tecla.Mudo;
                if (edge) t |= Tecla.FnI | Tecla.FnD | Tecla.PalaI | Tecla.PalaD;
                return t;
            }
        }
        public override bool DualSense { get { return ds5; } }
        public override ICanalHid Canal { get { return Usb && !edge ? hid : null; } }
        public override bool PuedeVibrar { get { return Usb; } }

        // Orden de vibracion por USB. En los dos modelos va primero el motor pequeno (derecho) y luego el grande (izquierdo).
        public static byte[] Vibracion(bool ds5, bool grande, bool pequeno)
        {
            byte g = (byte)(grande ? 160 : 0), p = (byte)(pequeno ? 160 : 0);
            return ds5 ? new byte[] { 0x02, 0x03, 0, p, g } : new byte[] { 0x05, 0x01, 0, 0, p, g };
        }

        public override void Vibrar(bool grande, bool pequeno)
        {
            bool si = grande || pequeno;
            if (!si && !vibro) return;
            vibro = si;
            try { hid.EscribirSalida(Vibracion(ds5, grande, pequeno)); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }

        public override bool PorLado { get { return Usb && ds5; } }
        public override Pulso Pulsar(bool grande, bool izquierdo, bool derecho, int ms)
        {
            // Sin esta orden, despues de una vibracion normal el mando puede ignorar la que llega por audio.
            try { hid.EscribirSalida(new byte[] { 0x02, 0, 0, 0, 0 }); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            var r = Haptica.Sonar(edge, grande ? Haptica.Grave : Haptica.Aguda, izquierdo, derecho, ms);
            if (r != Pulso.SinAudio || izquierdo != grande || derecho == grande) return r;
            // La grande a la izquierda y la pequena a la derecha se pueden pedir sin la salida de audio.
            Vibrar(grande, !grande); Thread.Sleep(ms); Vibrar(false, false);
            return Pulso.Bien;
        }

        public override void Dispose() { if (Usb && !Perdido) Vibrar(false, false); cerrar = true; hid.Dispose(); }
    }

    class InfoHid
    {
        public string Ruta; public int Pid;
        public bool PorBluetooth { get { return Ruta.IndexOf("{00001124-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase) >= 0; } } // el servicio HID de Bluetooth
    }

    class Hid : ICanalHid, IDisposable
    {
        static readonly int[] Pids = { 0x05C4, 0x09CC, 0x0CE6, 0x0DF2 };

        [StructLayout(LayoutKind.Sequential)] struct Interfaz { public int Tam; public Guid Clase; public int Marcas; public IntPtr Reservado; }
        [StructLayout(LayoutKind.Sequential)] struct Atributos { public int Tam; public ushort Vid, Pid, Version; }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Atributos a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, [Out] ushort[] caps);
        [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int tipo, [Out] byte[] v, ref ushort n, IntPtr p);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref Interfaz x);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW", SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref Interfaz x, IntPtr det, int n, out int falta, IntPtr d);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string n, uint acceso, int comp, IntPtr s, int crear, int marcas, IntPtr p);

        // Rutas de todos los HID presentes; sirve tambien para comprobar la busqueda sin mandos.
        public static List<string> Rutas()
        {
            var r = new List<string>();
            Guid g; HidD_GetHidGuid(out g);
            var s = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12); // presentes, por interfaz
            if (s == new IntPtr(-1)) return r;
            try
            {
                for (int i = 0; ; i++)
                {
                    var x = new Interfaz { Tam = Marshal.SizeOf(typeof(Interfaz)) };
                    if (!SetupDiEnumDeviceInterfaces(s, IntPtr.Zero, ref g, i, ref x)) break;
                    int n; SetupDiGetDeviceInterfaceDetail(s, ref x, IntPtr.Zero, 0, out n, IntPtr.Zero);
                    var m = Marshal.AllocHGlobal(Math.Max(n, 8));
                    try
                    {
                        Marshal.WriteInt32(m, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(s, ref x, m, n, out n, IntPtr.Zero)) r.Add(Marshal.PtrToStringUni(IntPtr.Add(m, 4)));
                    }
                    finally { Marshal.FreeHGlobal(m); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(s); }
            return r;
        }

        public static List<InfoHid> Buscar(int vid)
        {
            var r = new List<InfoHid>();
            foreach (var ruta in Rutas())
                using (var h = CreateFile(ruta, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    var a = new Atributos { Tam = Marshal.SizeOf(typeof(Atributos)) };
                    if (h.IsInvalid || !HidD_GetAttributes(h, ref a) || a.Vid != vid || !Pids.Contains(a.Pid)) continue;
                    var caps = Caps(h);
                    if (caps != null && caps[1] == 1 && (caps[0] == 5 || caps[0] == 4)) r.Add(new InfoHid { Ruta = ruta, Pid = a.Pid });
                }
            return r;
        }

        // HIDP_CAPS como lista de ushort: 0 uso, 1 pagina, 2 entrada, 3 salida, 4 feature, 30 valores de feature.
        static ushort[] Caps(SafeFileHandle h)
        {
            IntPtr p;
            if (!HidD_GetPreparsedData(h, out p)) return null;
            try { var c = new ushort[32]; return HidP_GetCaps(p, c) == 0x110000 ? c : null; }
            finally { HidD_FreePreparsedData(p); }
        }

        readonly SafeFileHandle ordenes, entrada;
        readonly FileStream flujo;
        readonly Dictionary<byte, int> largos = new Dictionary<byte, int>();
        readonly int largoFeature, largoSalida;
        public readonly int LargoEntrada;

        public Hid(InfoHid d)
        {
            ordenes = CreateFile(d.Ruta, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (ordenes.IsInvalid) throw new IOException("" + Marshal.GetLastWin32Error());
            var caps = Caps(ordenes);
            if (caps == null) { ordenes.Dispose(); throw new IOException("HID"); }
            LargoEntrada = caps[2]; largoSalida = caps[3]; largoFeature = caps[4];
            IntPtr p;
            if (caps[30] > 0 && HidD_GetPreparsedData(ordenes, out p))
            {
                ushort n = caps[30];
                var v = new byte[n * 72]; // HIDP_VALUE_CAPS
                if (HidP_GetValueCaps(2, v, ref n, p) == 0x110000)
                    for (int i = 0; i < n; i++)
                    {
                        int bits = BitConverter.ToUInt16(v, i * 72 + 18) * BitConverter.ToUInt16(v, i * 72 + 20), antes;
                        largos.TryGetValue(v[i * 72 + 2], out antes);
                        largos[v[i * 72 + 2]] = antes + bits / 8;
                    }
                HidD_FreePreparsedData(p);
            }
            entrada = CreateFile(d.Ruta, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (entrada.IsInvalid) { ordenes.Dispose(); throw new IOException("" + Marshal.GetLastWin32Error()); }
            flujo = new FileStream(entrada, FileAccess.ReadWrite, Math.Max(LargoEntrada, 1), true);
        }

        public byte[] LeerEntrada()
        {
            var b = new byte[LargoEntrada];
            int n = flujo.EndRead(flujo.BeginRead(b, 0, b.Length, null, null));
            if (n == 0) throw new IOException();
            if (n < b.Length) Array.Resize(ref b, n);
            return b;
        }

        public void EscribirSalida(byte[] d)
        {
            var b = new byte[Math.Max(largoSalida, d.Length)];
            d.CopyTo(b, 0);
            flujo.EndWrite(flujo.BeginWrite(b, 0, b.Length, null, null));
        }

        public void Escribir(byte id, params byte[] datos)
        {
            int justo;
            if (!largos.TryGetValue(id, out justo)) justo = largoFeature - 1;
            var b = new byte[Math.Max(justo, datos.Length) + 1];
            b[0] = id; datos.CopyTo(b, 1);
            if (HidD_SetFeature(ordenes, b, b.Length)) return;
            int error = Marshal.GetLastWin32Error();
            if (error == 87 && b.Length < largoFeature) // Windows rechazo el tamano sin enviar nada: se repite con el maximo
            {
                Array.Resize(ref b, largoFeature);
                if (HidD_SetFeature(ordenes, b, b.Length)) return;
                error = Marshal.GetLastWin32Error();
            }
            throw new IOException("HID " + id.ToString("X2") + ": " + error);
        }

        public byte[] Leer(byte id)
        {
            var b = new byte[Math.Max(largoFeature, 8)];
            b[0] = id;
            if (!HidD_GetFeature(ordenes, b, b.Length)) throw new IOException("HID " + id.ToString("X2") + ": " + Marshal.GetLastWin32Error());
            return b;
        }

        public void Dispose() { flujo.Dispose(); entrada.Dispose(); ordenes.Dispose(); }
    }

    // ---------------------------------------------------------------- calibracion
    class CalibracionException : Exception { public CalibracionException(string m) : base(m) { } }

    // Todo queda en la memoria temporal del mando hasta llamar a Guardar: si se reinicia, vuelve a lo anterior.
    class Calibrador
    {
        readonly ICanalHid c;
        readonly bool ds5;
        public int Pausa = 200; // las pruebas la quitan
        byte[] original;        // valores que tenia el DualSense al conectarlo
        public bool Listo { get; private set; }
        public bool PuedeDeshacer { get { return original != null; } }

        public Calibrador(ICanalHid canal, bool dualSense) { c = canal; ds5 = dualSense; }

        static uint Cabeza(byte[] d) { return (uint)(d[0] << 24 | d[1] << 16 | d[2] << 8 | d[3]); }
        void Esperar() { if (Pausa > 0) Thread.Sleep(Pausa); }

        // Comprueba que sea un mando original que entiende estas ordenes, sin cambiarle nada.
        public void Preparar()
        {
            if (Listo) return;
            const string Copia = "Este mando no contesta como un original de Sony, así que no se puede calibrar desde aquí. Las pruebas sí funcionan.";
            try
            {
                if (ds5)
                {
                    var i = c.Leer(0x20);
                    if (i[0] != 0x20) throw new CalibracionException(Copia);
                    int ano;
                    var fecha = Encoding.ASCII.GetString(i, 1, 11).Trim('\0', ' ');
                    if (fecha.Length < 4 || !int.TryParse(fecha.Substring(fecha.Length - 4), out ano) || ano > DateTime.Now.Year) throw new CalibracionException(Copia);
                    if (ano < 2022) throw new CalibracionException("El programa interno del mando es muy antiguo. Actualízalo desde una PS5 o con la app de Sony para PC, y vuelve a intentarlo.");
                    original = LeerAjuste();
                    if (original == null) throw new CalibracionException(Copia);
                }
                else
                {
                    if (c.Leer(0xA3)[0] != 0xA3) throw new CalibracionException(Copia);
                    c.Leer(0x81); // un clon no contesta
                }
                if (!Protegida()) { Cerrar(); if (!Protegida()) throw new CalibracionException("La memoria del mando no está protegida y un error quedaría guardado. Desconéctalo, vuelve a conectarlo y repite."); }
            }
            catch (IOException) { throw new CalibracionException(Copia); }
            Listo = true;
        }

        byte[] LeerAjuste()
        {
            c.Escribir(0x80, 12, 2); Esperar();
            var d = c.Leer(0x81);
            return d.Length >= 28 && d[0] == 0x81 && d[1] == 12 && (d[2] == 2 || d[2] == 4) && d[3] == 2 ? d.Skip(4).Take(24).ToArray() : null;
        }

        bool Protegida()
        {
            if (ds5) { c.Escribir(0x80, 3, 3); var d = c.Leer(0x81); return d[1] == 3 && d[2] == 3 && d[3] == 2 && d[4] == 1; }
            c.Escribir(0x08, 0xFF, 0, 12);
            return c.Leer(0x11)[1] == 1;
        }

        void Cerrar() { if (ds5) { c.Escribir(0x80, 3, 1); c.Leer(0x81); } else c.Escribir(0xA0, 10, 1, 0); }

        // paso: 1 empezar, 2 terminar, 3 muestra; que: 1 centro, 2 recorrido.
        void Orden(byte paso, uint que)
        {
            bool bien;
            uint a, estado = paso == 2 ? 2u : 1u;
            if (ds5)
            {
                c.Escribir(0x82, paso, 1, (byte)que); Esperar();
                a = Cabeza(c.Leer(0x83));
                bien = a == (0x83010000 | que << 8 | estado);
            }
            else
            {
                c.Escribir(0x90, paso, 1, (byte)que); Esperar();
                a = Cabeza(c.Leer(0x91));
                uint b = Cabeza(c.Leer(0x92));
                bien = a == (0x91010000 | que << 8 | estado) && b == (0x92010000 | que << 8 | (paso == 2 ? 1u : 0xFFu));
            }
            if (!bien) throw new CalibracionException("El mando no aceptó la calibración. No se guardó nada.");
        }

        public void CentroEmpezar() { Orden(1, 1); }
        public void CentroMuestra() { Orden(3, 1); }
        public void CentroTerminar() { Orden(2, 1); }
        public void RecorridoEmpezar() { Orden(1, 2); }
        public void RecorridoTerminar() { Orden(2, 2); }

        // Reinicia el mando: descarta lo que no se haya guardado. Windows lo ve desconectarse y volver.
        public void Descartar()
        {
            try { if (ds5) c.Escribir(0x80, 1, 1); else c.Escribir(0xA0, 4, 1, 0); }
            catch (IOException) { } // al reiniciarse puede cortar antes de contestar
        }

        // Devuelve al DualSense los valores que tenia al conectarlo.
        public void Deshacer() { c.Escribir(0x80, new byte[] { 12, 1 }.Concat(original).ToArray()); Esperar(); }

        // Graba en la memoria permanente y la vuelve a proteger.
        public void Guardar()
        {
            try
            {
                if (ds5) { c.Escribir(0x80, 3, 2, 101, 50, 64, 12); c.Leer(0x81); }
                else c.Escribir(0xA0, 10, 2, 0x3E, 0x71, 0x7F, 0x89);
                Esperar();
            }
            finally { Cerrar(); } // nunca dejarla abierta, aunque falle lo anterior
            Esperar();
            if (!Protegida()) throw new CalibracionException("El mando no confirmó el guardado. Desconéctalo, vuelve a conectarlo y repite la prueba para ver cómo quedó.");
        }
    }
}
