using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ConsoleRepairToolkit
{
    // Imita el REPL crudo de MicroPython lo justo para probar la subida.
    class FakePico : ILink
    {
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
        public bool Rebooted, Corrupt;
        public string Version = "(1, 29, 0, '')";
        readonly Queue<byte> output = new Queue<byte>();
        readonly StringBuilder code = new StringBuilder();
        readonly List<byte> tmp = new List<byte>();
        bool raw;
        void Out(string s) { foreach (var b in Encoding.ASCII.GetBytes(s)) output.Enqueue(b); }
        public int Read(byte[] b, int ms) { int n = 0; while (n < b.Length && n < 7 && output.Count > 0) b[n++] = output.Dequeue(); return n; }
        public void Write(byte[] d)
        {
            foreach (var b in d)
            {
                if (b == 1) { raw = true; code.Clear(); Out("raw REPL; CTRL-B to exit\r\n>"); }
                else if (b == 2) raw = false;
                else if (b == 3) code.Clear();
                else if (b == 4) { if (raw) Run(); else Rebooted = true; }
                else code.Append((char)b);
            }
        }
        void Run()
        {
            var c = code.ToString(); code.Clear();
            string stdout = "";
            var hex = Regex.Match(c, "unhexlify\\('([0-9A-F]+)'\\)");
            if (c.Contains("sys.implementation")) stdout = Version + "\r\n";
            else if (c.Contains("open('tmp.new','wb')")) tmp.Clear();
            else if (hex.Success)
            {
                var h = hex.Groups[1].Value;
                for (int i = 0; i < h.Length; i += 2) tmp.Add(Convert.ToByte(h.Substring(i, 2), 16));
                stdout = "256\r\n";
            }
            else if (c.Contains("sha256")) stdout = Uf2.Sha(Corrupt ? new byte[1] : tmp.ToArray()) + "\r\n";
            var ren = Regex.Match(c, "rename\\('tmp.new','(.+?)'\\)");
            if (ren.Success) Files[ren.Groups[1].Value] = tmp.ToArray();
            Out("OK" + stdout + "\x04\x04>");
        }
    }

    class MandoSimulado : Mando
    {
        public SonyFalso Falso;
        public bool Ds5 = true, Cerrado, Edge;
        public MandoSimulado(string n, bool sony) { Nombre = n; Sony = sony; Usb = true; }
        public void Pon(EstadoMando e, long ms) { Llego(e, ms); }
        public void Desconectar() { Perdido = true; }
        public override ICanalHid Canal { get { return Usb ? Falso : null; } }
        public override bool DualSense { get { return Ds5; } }
        public override bool PuedeVibrar { get { return Usb; } }
        public readonly List<string> Motores = new List<string>();
        public Pulso Responde = Pulso.Bien;
        public override bool PorLado { get { return Usb && Ds5 && Sony; } }
        public override Pulso Pulsar(bool grande, bool izquierdo, bool derecho, int ms) { lock (Motores) Motores.Add((grande ? "G" : "P") + (izquierdo ? "i" : "-") + (derecho ? "d" : "-")); return Responde; }
        public override void Vibrar(bool grande, bool pequeno) { lock (Motores) Motores.Add((grande ? "G" : "-") + (pequeno ? "P" : "-")); }
        public override Tecla Tiene { get { return Edge ? (Tecla)0x7FFFFF : Sony ? (Tecla)0x7FFFF : (Tecla)0xFFFF; } }
        public override void Dispose() { Cerrado = true; }
    }

    // Contesta como un mando de Sony original y anota cada orden recibida.
    class SonyFalso : ICanalHid
    {
        public bool Ds5, Clon, Abierta, Rechaza, SeReinicio, FallaAlAbrir;
        public string Fecha = "Jun 19 2023";
        public byte[] Ajuste = Enumerable.Range(1, 24).Select(x => (byte)x).ToArray();
        public readonly List<string> Ordenes = new List<string>();
        byte[] ultima = new byte[8];
        public void Escribir(byte id, params byte[] d)
        {
            Ordenes.Add(id.ToString("X2") + ":" + BitConverter.ToString(d).Replace("-", ""));
            if (id == 0x80 || id == 0x82 || id == 0x90) ultima = d;
            if (Ds5 && id == 0x80 && d[0] == 3 && d[1] < 3) Abierta = d[1] == 2;
            if (!Ds5 && id == 0xA0 && d[0] == 10) Abierta = d[1] == 2;
            if (Ds5 && id == 0x80 && d[0] == 12 && d[1] == 1) Ajuste = d.Skip(2).ToArray();
            if (FallaAlAbrir && Abierta) throw new IOException("corte");
            if ((id == 0x80 && d[0] == 1) || (id == 0xA0 && d[0] == 4)) SeReinicio = true;
        }
        public byte[] Leer(byte id)
        {
            var r = new byte[64]; r[0] = id;
            if (Clon && id != 0x20 && id != 0xA3) throw new IOException("clon");
            byte paso = ultima[0], que = ultima.Length > 2 ? ultima[2] : (byte)0, estado = (byte)(Rechaza ? 9 : paso == 2 ? 2 : 1);
            if (id == 0x20) Encoding.ASCII.GetBytes(Fecha).CopyTo(r, 1);
            if (id == 0x81 && Ds5 && ultima[0] == 12) { r[1] = 12; r[2] = 2; r[3] = 2; Ajuste.CopyTo(r, 4); }
            if (id == 0x81 && Ds5 && ultima[0] == 3) { r[1] = 3; r[2] = 3; r[3] = 2; r[4] = (byte)(Abierta ? 0 : 1); }
            if (id == 0x83 || id == 0x91) { r[1] = 1; r[2] = que; r[3] = estado; }
            if (id == 0x92) { r[1] = 1; r[2] = que; r[3] = (byte)(paso == 2 ? 1 : 0xFF); }
            if (id == 0x11) r[1] = (byte)(Abierta ? 0 : 1);
            return r;
        }
    }

    static class Pruebas
    {
        static void Check(bool ok, string what) { if (!ok) throw new Exception("FALLA: " + what); Console.WriteLine("ok  " + what); }
        static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }

        static byte[] Png(Visual v, int w, int h)
        {
            var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v);
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
            using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); }
        }

        static void Icono(string path)
        {
            var sizes = new[] { 16, 32, 48, 256 };
            var png = sizes.Select(n =>
            {
                var v = new DrawingVisual();
                using (var d = v.RenderOpen())
                {
                    double k = n / 32.0;
                    d.PushTransform(new ScaleTransform(k, k));
                    d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x1C, 0x7A, 0x57)), null, new Rect(0, 0, 32, 32), 7, 7);
                    var onda = new Pen(Brushes.White, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                    d.DrawGeometry(null, onda, Geometry.Parse("M5,21 L10,21 L10,11 L16,11 L16,21 L22,21 L22,11 L27,11"));
                }
                return Png(v, n, n);
            }).ToArray();
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int pos = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0); w.Write((short)1); w.Write((short)32); // 256 se guarda como 0
                    w.Write(png[i].Length); w.Write(pos); pos += png[i].Length;
                }
                foreach (var p in png) w.Write(p);
            }
        }

        static void Foto(Ventana v, string path)
        {
            v.Win.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
            var c = (FrameworkElement)v.Win.Content;
            var fondo = new DrawingVisual();
            using (var d = fondo.RenderOpen())
            {
                var r = new Rect(0, 0, c.ActualWidth, c.ActualHeight);
                d.DrawRectangle(v.Win.Background, null, r); d.DrawRectangle(new VisualBrush(c) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = r }, null, r);
            }
            File.WriteAllBytes(path, Png(fondo, (int)c.ActualWidth, (int)c.ActualHeight));
        }

        static void Boton(Ventana v, string nombre)
        {
            ((System.Windows.Controls.Button)v.Win.FindName(nombre)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }

        // Espera la foto y comprueba que sea la buena y no la de respaldo.
        static void Esperar(Ventana v, string nombre)
        {
            var img = (System.Windows.Controls.Image)v.Win.FindName("foto");
            var fin = DateTime.UtcNow.AddSeconds(25);
            while (img.Source == null && DateTime.UtcNow < fin) Turno(v);
            Check(img.Source != null, "foto " + nombre);
            var p = Placa.Todas.First(x => x.Nombre == nombre);
            var b = (System.Windows.Media.Imaging.BitmapSource)img.Source;
            if (p.Recorte.HasArea) Check(b.PixelWidth == p.Recorte.Width && b.PixelHeight == p.Recorte.Height, "foto grande " + nombre + " " + b.PixelWidth + "x" + b.PixelHeight);
        }

        static void Marcas()
        {
            foreach (var p in Placa.Todas.Where(x => x.Marcas != null))
            {
                Check(p.Marcas.Length == 3 && p.Respaldo != null, "marcas " + p.Nombre);
                var foco = p.FocoEnVista(p.Recorte.Width, p.Recorte.Height);
                Check(new Rect(0, 0, p.Recorte.Width, p.Recorte.Height).Contains(foco) && p.Marcas.All(m => foco.Contains(p.EnVista(m.En))), "puntos a la vista " + p.Nombre);
            }
            // Conector AARDVARK visto con el texto al derecho: 1 arriba a la izquierda, 2 a su derecha, 3 debajo del 1.
            foreach (var p in Placa.Todas.Where(x => x.Xbox))
            {
                Point sda = p.EnVista(p.Marcas[0].En), scl = p.EnVista(p.Marcas[1].En), gnd = p.EnVista(p.Marcas[2].En);
                Check(sda.X == scl.X && sda.Y > scl.Y && gnd.Y == scl.Y && gnd.X > scl.X, "orden de pines " + p.Nombre);
            }
        }

        // Sin la foto buena debe salir el esquema incluido, con sus propios colores y sin marcas de la app.
        static void SinConexion(Ventana v)
        {
            var p = Placa.Todas.First(x => x.Nombre == "Series X");
            string url = p.Url, archivo = p.Archivo;
            p.Url = "http://127.0.0.1:9/"; p.Archivo = "no_existe.jpg";
            v.AbrirPuntos();
            var img = (System.Windows.Controls.Image)v.Win.FindName("foto");
            var fin = DateTime.UtcNow.AddSeconds(25);
            while (img.Source == null && DateTime.UtcNow < fin) Turno(v);
            Check(img.Source != null && ((System.Windows.Media.Imaging.BitmapSource)img.Source).PixelWidth == p.Respaldo.Recorte.Width
                && ((System.Windows.Controls.Canvas)v.Win.FindName("marcas")).Children.Count == 0, "esquema de respaldo sin conexion");
            p.Url = url; p.Archivo = archivo;
        }

        static void Turno(Ventana v)
        {
            var marco = new DispatcherFrame();
            v.Win.Dispatcher.BeginInvoke(new Action(() => marco.Continue = false), DispatcherPriority.ApplicationIdle);
            Dispatcher.PushFrame(marco);
            System.Threading.Thread.Sleep(20);
        }

        static bool Visible(Ventana v, string nombre) { return ((UIElement)v.Win.FindName(nombre)).Visibility == Visibility.Visible; }

        static IEnumerable<string> Textos(DependencyObject d)
        {
            var e = d as FrameworkElement;
            if (e != null && (e.Name == "idiomas" || e.Name == "registro")) yield break;
            var t = d as System.Windows.Controls.TextBlock;
            var c = d as System.Windows.Controls.ContentControl;
            if (t != null) yield return t.Text;
            if (c != null && c.Content is string) yield return (string)c.Content;
            if (e != null && e.ToolTip is string) yield return (string)e.ToolTip;
            yield return System.Windows.Automation.AutomationProperties.GetName(d);
            foreach (var h in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) foreach (var x in Textos(h)) yield return x;
        }

        static void SinEspanol(Ventana v, string donde)
        {
            var malos = Textos(v.Win).Where(x => Regex.IsMatch(x, @"[áéíóúñ¿«]|\b(la|el|los|de|con|para|una?|no hay|registro|foto)\b", RegexOptions.IgnoreCase) && x != "Idioma / Language").ToList();
            Check(malos.Count == 0, "todo en ingles: " + donde + (malos.Count > 0 ? " -> " + string.Join(" | ", malos) : ""));
        }

        // Cada texto que el codigo pide traducir debe estar en Idioma.cs.
        static void Traducciones()
        {
            foreach (var f in new[] { "Ventana.cs", "Nucleo.cs", "Hdmi.cs", "VistaMando.cs" })
                foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine("app", f)), "\\bT\\(\"((?:[^\"\\\\]|\\\\.)*)\"\\)"))
                {
                    var t = Regex.Unescape(m.Groups[1].Value);
                    if (!Idioma.Tiene(t)) throw new Exception("FALLA: sin traducir en " + f + ": " + t);
                }
            foreach (var p in Placa.Todas.Concat(Placa.Todas.Where(x => x.Respaldo != null).Select(x => x.Respaldo)))
                if (!Idioma.Tiene(p.Nota) || (p.Modelos != null && !p.Modelos.StartsWith("CFI-") && !Idioma.Tiene(p.Modelos))) throw new Exception("FALLA: nota sin traducir: " + p.Nota);
            foreach (Match m in Regex.Matches(File.ReadAllText("app\\Mando.cs"), "(?:CalibracionException\\(|Copia = )\"([^\"]+)\""))
                if (!Idioma.Tiene(m.Groups[1].Value)) throw new Exception("FALLA: sin traducir en Mando.cs: " + m.Groups[1].Value);
            foreach (Match m in Regex.Matches(File.ReadAllText("app\\Actualizador.cs"), "InvalidDataException\\(\"([^\"]+ [^\"]+)\""))
                if (!Idioma.Tiene(m.Groups[1].Value)) throw new Exception("FALLA: sin traducir en Actualizador.cs: " + m.Groups[1].Value);
            foreach (var t in ConsolaHdmi.Todas.Select(x => x.Nota).Concat(Enumerable.Range(1, 19).Select(PinHdmi.Funcion)))
                if (!Idioma.Tiene(t)) throw new Exception("FALLA: texto de HDMI sin traducir: " + t);
            Console.WriteLine("ok  textos traducidos");
        }

        // El boton de regreso esta en el mismo punto, arriba a la izquierda, en todas las paginas.
        static void Regresos(Ventana v)
        {
            Func<string, Point> donde = n => { Turno(v); return ((UIElement)v.Win.FindName(n)).TranslatePoint(new Point(), (UIElement)v.Win.Content); };
            var p = donde("volver");
            v.AbrirPuntos(); var puntos = donde("cerrarPuntos"); Boton(v, "cerrarPuntos"); Boton(v, "volver");
            Boton(v, "hdmi"); var hdmi = donde("cerrarHdmi"); Boton(v, "cerrarHdmi");
            Boton(v, "mandos"); var mandos = donde("cerrarMando"); Boton(v, "cerrarMando");
            Check(p.X < 40 && p.Y < 40 && p == puntos && p == hdmi && p == mandos, "regreso en el mismo lugar " + p);
            Check(Visible(v, "inicio"), "HDMI y mandos regresan al inicio");
            Boton(v, "uart");
        }

        static void Idiomas(string dir)
        {
            var guardado = Path.Combine(Carpeta.Ruta, "idioma.txt");
            if (File.Exists(guardado)) File.Delete(guardado);
            var v = new Ventana { Animar = false };
            v.Win.Show();
            Check(Visible(v, "idiomas"), "pregunta el idioma la primera vez");
            Foto(v, Path.Combine(dir, "idioma.png"));
            Boton(v, "idiomaEs");
            var antes = Textos(v.Win).ToList();
            Boton(v, "idioma"); Check(Visible(v, "idiomas"), "el boton abre el menu de idioma");
            Boton(v, "idiomaEn");
            Check(!Visible(v, "idiomas") && v.Win.Title == "ConsoleRepair Toolkit" && File.ReadAllText(guardado) == "en", "elige ingles y lo guarda");
            SinEspanol(v, "inicio"); Foto(v, Path.Combine(dir, "en-inicio.png"));
            Check(Visible(v, "inicio") && !Visible(v, "lectura"), "abre en el inicio");
            Boton(v, "uart"); Check(!Visible(v, "inicio") && Visible(v, "lectura"), "UART es una seccion del inicio"); Regresos(v);
            v.CambiarModo(1); Boton(v, "volver"); Check(Visible(v, "inicio") && !Visible(v, "lectura"), "vuelve al inicio");
            Boton(v, "uart"); Check(((System.Windows.Controls.RadioButton)v.Win.FindName("modo1")).IsChecked == true, "conserva la consola elegida");
            for (int i = 0; i < 4; i++) { v.CambiarModo(i); SinEspanol(v, "modo " + i); if (i != 2) Foto(v, Path.Combine(dir, "en-" + i + ".png")); }
            foreach (var i in new[] { 0, 1 })
            {
                v.CambiarModo(i); v.AbrirPuntos(); Esperar(v, i == 0 ? "EDM-010 / 020" : "Series X");
                SinEspanol(v, "puntos " + i); Foto(v, Path.Combine(dir, "en-puntos-" + i + ".png"));
                Boton(v, "cerrarPuntos");
            }
            v.Win.Close();

            v = new Ventana { Animar = false };
            v.Win.Show();
            Check(!Visible(v, "idiomas") && Idioma.Ingles, "recuerda el idioma y no vuelve a preguntar");
            v.Win.Width = v.Win.MinWidth; v.Win.Height = v.Win.MinHeight; Foto(v, Path.Combine(dir, "en-inicio-minimo.png")); v.AbrirLectura(); Foto(v, Path.Combine(dir, "en-minimo.png"));
            Boton(v, "volver"); Boton(v, "idiomaEs"); Foto(v, Path.Combine(dir, "inicio.png"));
            Check(Textos(v.Win).SequenceEqual(antes), "vuelve al espanol completo");
            v.Win.Close();
            var raros = Idioma.Faltan.Except(new[] { "ConsoleRepair Toolkit", "PlayStation 5", "Xbox Series X", "Xbox Series S", "AARDVARK", "+", "−" }).Where(x => !x.StartsWith("CFI-")).ToList();
            Check(raros.Count == 0, "sin textos por traducir " + string.Join(" | ", raros));
        }

        static string Aviso(Ventana v) { return Visible(v, "velo") ? ((System.Windows.Controls.TextBlock)v.Win.FindName("avisoTitulo")).Text : ""; }
        static void EsperarAviso(Ventana v, string titulo, string que)
        {
            var fin = DateTime.UtcNow.AddSeconds(6);
            while (Aviso(v) != titulo && DateTime.UtcNow < fin) Turno(v);
            Check(Aviso(v) == titulo, que);
        }

        // Las tablas, puestas en el orden del tester, deben dar lo publicado por la fuente.
        static void MedidasHdmi()
        {
            var usados = Enumerable.Range(1, 19).Select(PinHdmi.EnTester).ToList();
            Check(usados.Distinct().Count() == 19 && Enumerable.Range(1, 19).All(p => PinHdmi.DeTester(PinHdmi.EnTester(p)) == p), "cada pin HDMI tiene su contacto");
            Check(string.Join(",", Enumerable.Range(1, 24).Except(usados)) == "1,12,13,23,24", "GND y contacto libre del tester");
            foreach (var c in ConsolaHdmi.Todas)
            {
                Check(c.Pines.Length == 19 && c.Pines.All(x => x == "OL" || Regex.IsMatch(x, @"^0\.\d\d$")) && Enumerable.Range(1, 19).All(p => PinHdmi.EsGnd(p) == (c.Pines[p - 1] == "0.07")), "tabla HDMI " + c.Nombre);
            }
            Func<string, string> tester = n => string.Join(" ", Enumerable.Range(1, 24).Select(i => PinHdmi.DeTester(i)).Select(p => p == 0 ? "GND" : p < 0 ? "OL" : ConsolaHdmi.Todas.First(c => c.Nombre == n).Pines[p - 1]));
            Check(tester("Series X") == "GND 0.80 0.07 0.80 0.80 0.07 0.80 0.80 0.07 0.80 0.80 GND GND 0.07 0.80 0.66 0.60 0.66 0.68 0.07 0.65 0.70 OL GND", "orden de la Series X como en el tester");
            Check(tester("One X") == "GND 0.66 0.07 0.68 0.68 0.07 0.66 0.77 0.07 0.76 0.66 GND GND 0.07 0.65 0.64 0.57 0.66 0.69 0.07 0.64 0.70 OL GND", "orden de la One X como en el tester");
        }

        static void VentanaHdmi(string dir)
        {
            foreach (var ingles in new[] { false, true })
            {
                var v = new Ventana { Animar = false };
                v.Win.Show(); Boton(v, ingles ? "idiomaEn" : "idiomaEs");
                string l = ingles ? "en-" : "";
                foreach (var modo in new[] { 0, 1, 2 })
                {
                    v.CambiarModo(modo); Boton(v, "hdmi");
                    var elegida = ((System.Windows.Controls.WrapPanel)v.Win.FindName("hdmiConsolas")).Children.OfType<System.Windows.Controls.RadioButton>().Single(r => r.IsChecked == true);
                    Check(v.Hdmi.Abierta && (string)elegida.Content == new[] { "PS5", "Series X", "Series S" }[modo], "HDMI abre en la consola elegida " + modo);
                    if (modo == 0) Foto(v, Path.Combine(dir, l + "hdmi.png"));
                    Boton(v, "cerrarHdmi"); Check(!v.Hdmi.Abierta, "cerrar HDMI");
                }
                Boton(v, "uart"); Boton(v, "volver"); Boton(v, "hdmi");
                Check(((System.Windows.Media.SolidColorBrush)v.Win.FindResource("Acento")).Color == Color.FromRgb(0x62, 0xAE, 0xFF), "HDMI no hereda el color de Xbox");
                var consolas = ((System.Windows.Controls.WrapPanel)v.Win.FindName("hdmiConsolas")).Children;
                Check(consolas.Count == ConsolaHdmi.Todas.Length, "todas las consolas en la lista");
                foreach (System.Windows.Controls.RadioButton r in consolas)
                {
                    r.IsChecked = true;
                    for (int p = 1; p <= 19; p++) { v.Hdmi.ElegirPin(p); if (ingles) foreach (var t in Textos(v.Win)) if (Regex.IsMatch(t, "[áéíóúñ¿]") && t != "Español") throw new Exception("FALLA: HDMI sin traducir: " + t); }
                }
                ((System.Windows.Controls.RadioButton)consolas[0]).IsChecked = true;
                v.Hdmi.ElegirPin(15);
                v.Win.Width = v.Win.MinWidth; v.Win.Height = v.Win.MinHeight;
                Check(((UIElement)v.Win.FindName("hdmiAlerta")).IsVisible, "alerta roja en las medidas");
                Foto(v, Path.Combine(dir, l + "hdmi-minimo.png")); if (ingles) SinEspanol(v, "HDMI medidas");
                Boton(v, "hdmiVista"); Foto(v, Path.Combine(dir, l + "hdmi-adaptador.png")); if (ingles) SinEspanol(v, "HDMI adaptador");
                Check(((UIElement)v.Win.FindName("hdmiAlerta")).IsVisible, "alerta roja en el adaptador");
                Check(Visible(v, "hdmiAdaptador") && !Visible(v, "hdmiMedidas"), "diagrama del adaptador");
                v.Win.Close();
            }
            Check(Idioma.Faltan.All(t => !Regex.IsMatch(t, "HDMI|pin|tester")), "HDMI sin textos por traducir");
            Idioma.Ingles = false;
            File.WriteAllText(Path.Combine(Carpeta.Ruta, "idioma.txt"), "es");
        }

        static void LecturaMandos()
        {
            EstadoMando e;
            var d = new byte[64]; d[0] = 1; d[1] = 255; d[2] = 0; d[3] = 128; d[4] = 128; d[5] = 255; d[6] = 51; d[8] = 0x28; d[9] = 0x41; d[10] = 0x05; d[53] = 0x17;
            Check(MandoSony.Interpretar(d, true, true, out e) && e.LX == 1 && e.LY == -1 && Math.Abs(e.RX) < 0.01 && e.L2 == 1 && Math.Abs(e.R2 - 0.2) < 0.001 && e.Bateria == 75
                && e.Botones == (Tecla.Sur | Tecla.L1 | Tecla.L3 | Tecla.Inicio | Tecla.Mudo), "lee DualSense por USB");
            var bt = new byte[78]; bt[0] = 0x31; Array.Copy(d, 1, bt, 2, 60); EstadoMando b;
            Check(MandoSony.Interpretar(bt, true, false, out b) && b.Equals(e), "lee DualSense por Bluetooth");
            d = new byte[64]; d[0] = 1; d[1] = d[2] = d[3] = d[4] = 128; d[5] = 0x11; d[6] = 0x28; d[7] = 0x02; d[8] = 255; d[9] = 51; d[30] = 0x1B;
            Check(MandoSony.Interpretar(d, false, true, out e) && e.L2 == 1 && Math.Abs(e.R2 - 0.2) < 0.001 && e.Bateria == 100
                && e.Botones == (Tecla.Arriba | Tecla.Derecha | Tecla.Oeste | Tecla.R2 | Tecla.Menu2 | Tecla.Tactil), "lee DualShock 4 por USB");
            bt = new byte[78]; bt[0] = 0x11; Array.Copy(d, 1, bt, 3, 60);
            Check(MandoSony.Interpretar(bt, false, false, out b) && b.Equals(e), "lee DualShock 4 por Bluetooth");
            Check(!MandoSony.Interpretar(new byte[64], true, true, out e) && !MandoSony.Interpretar(new byte[3], true, true, out e), "ignora datos desconocidos");
            var x = MandoXbox.Interpretar(0x1000 | 0x0100 | 0x0010 | 0x0001, 255, 0, -32768, 32767, 0, 0);
            Check(x.LX == -1 && x.LY == -1 && x.L2 == 1 && x.Botones == (Tecla.Sur | Tecla.L1 | Tecla.Menu2 | Tecla.Arriba | Tecla.L2), "lee mando de Xbox");

            var p = new Palanca();
            Girar((a, c) => p.Mover(a, c, 0), 1, 0); Check(p.Completo && p.Error < 0.01 && p.LadosCortos().Count == 0, "circulo perfecto: 0 % de error");
            p.Reiniciar(); Girar((a, c) => p.Mover(a, c, 0), 0.9, 0); Check(Math.Abs(p.Error - 10) < 0.01, "circulo al 90 %: 10 % de error");
            p.Reiniciar(); Girar((a, c) => p.Mover(Math.Max(a, -0.8), c, 0), 1, 0); Check(p.LadosCortos().SequenceEqual(new[] { 2 }), "detecta que no llega a la izquierda");
            p.Reiniciar(); p.Mover(0.1, 0, 0); p.Mover(0.1, 0, 300); Check(!p.Medido, "no mide el centro antes de tiempo");
            p.Mover(0.1, 0, 700); Check(Math.Abs(p.Centro - 0.1) < 0.001 && VistaMando.JuzgarCentro(p.Centro) == 1 && VistaMando.JuzgarCentro(0.03) == 0 && VistaMando.JuzgarCentro(0.3) == 2, "mide el centro con el stick suelto");
            p.Mover(1, 0, 800); p.Mover(1, 0, 3000); Check(Math.Abs(p.Centro - 0.1) < 0.001, "un stick apretado no cuenta como centro");
            p.Reiniciar(); for (int i = 0; i < 400; i++) p.Mover(0.02 + (i % 2 == 0 ? 0.01 : -0.01), 0, i * 4);
            Check(p.Medido && Math.Abs(p.Ruido - 0.02) < 1e-9 && Math.Abs(p.Sigma - 0.01) < 1e-4 && Math.Abs(p.ReposoX - 0.02) < 5e-4 && p.ZonaMuerta == 4, "mide ruido, desviacion y zona muerta en reposo");
            for (int i = 0; i < 60; i++) p.Mover(0.02 + i * 0.016, 0, 1600 + i * 4);
            Check(Math.Abs(p.Ruido - 0.02) < 1e-9, "empezar a mover el stick no cuenta como ruido");
            p.Reiniciar(); for (int i = 0; i < 1000; i++) p.Mover(-0.3 + i * 0.0006, 0, i * 4); Check(!p.Medido, "moverlo despacio por el centro no es reposo");
            Check(Math.Abs(p.Izquierda - 0.3) < 1e-9 && Math.Abs(p.Derecha - 0.2994) < 1e-6, "guarda el alcance de cada lado");
            Check(Esfera.Tono(0.8).B < Esfera.Tono(1).B && Esfera.Tono(1.2).B == Esfera.Tono(1).B && Esfera.Tono(1.2).R > Esfera.Tono(1).R, "ambar si no llega, violeta si se pasa");
            p.Reiniciar(); for (int i = 0; i < 2000; i++) p.Mover(0.02 + (i > 900 && i < 960 ? 0.1 * Math.Sin((i - 900) * Math.PI / 60) : 0), 0, i * 4);
            Check(p.Ruido < 0.01 && p.Quieto, "un roce de la mano no cuenta como ruido del stick");
            for (int i = 0; i < 300; i++) p.Mover(0.02 + (i % 2) * 0.03, 0, 8000 + i * 4); bool alto = p.Ruido > 0.029; for (int i = 0; i < 300; i++) p.Mover(0.02 + (i % 2) * 0.01, 0, 9200 + i * 4);
            Check(alto && Math.Abs(p.Ruido - 0.01) < 1e-9 && Math.Abs(p.Sigma - 0.005) < 1e-4, "el ruido es el actual: sube y vuelve a bajar");
            for (int i = 0; i < 250; i++) p.Mover(0.02 + i * 0.001, 0, 10400 + i * 4); Check(!p.Quieto, "sabe cuando el stick se esta moviendo");
            var hz = new MandoSimulado("x", true); for (int i = 0; i <= 500; i++) hz.Pon(new EstadoMando(), i * 4); hz.Pon(new EstadoMando(), 2030);
            Check(hz.PorSegundo == 250 && hz.Pausa == 30, "cuenta lecturas por segundo y la pausa mayor");
            Check(Hid.Rutas().Count > 0, "Windows entrega la lista de dispositivos HID"); Mandos.Buscar();
        }

        static void Girar(Action<double, double> f, double r, double fase) { for (int i = 0; i < 480; i++) { double a = fase + i * Math.PI / 240; f(r * Math.Cos(a), r * Math.Sin(a)); } }

        static void Calibraciones()
        {
            foreach (var ds5 in new[] { true, false })
            {
                string n = ds5 ? " DualSense" : " DualShock 4";
                var f = new SonyFalso { Ds5 = ds5 };
                var c = new Calibrador(f, ds5) { Pausa = 0 };
                c.Preparar(); f.Ordenes.Clear();
                c.CentroEmpezar(); for (int i = 0; i < 4; i++) c.CentroMuestra(); c.CentroTerminar(); c.RecorridoEmpezar(); c.RecorridoTerminar();
                string id = ds5 ? "82:" : "90:", m = id + "030101 ";
                Check(string.Join(" ", f.Ordenes) == id + "010101 " + m + m + m + m + id + "020101 " + id + "010102 " + id + "020102", "ordenes de calibracion" + n);
                f.Ordenes.Clear(); c.Guardar();
                Check(string.Join(" ", f.Ordenes) == (ds5 ? "80:03026532400C 80:0301 80:0303" : "A0:0A023E717F89 A0:0A0100 08:FF000C") && !f.Abierta, "guarda y vuelve a proteger" + n);
                f.Ordenes.Clear(); f.FallaAlAbrir = true; Check(Throws(c.Guardar) && !f.Abierta, "si el guardado falla, no deja la memoria abierta" + n); f.FallaAlAbrir = false;
                f.Rechaza = true; Check(Throws(c.CentroEmpezar), "avisa si el mando rechaza" + n);
                f.Ordenes.Clear(); c.Descartar(); Check(f.SeReinicio && f.Ordenes.Single() == (ds5 ? "80:0101" : "A0:040100"), "descarta reiniciando" + n);

                f = new SonyFalso { Ds5 = ds5, Clon = true }; c = new Calibrador(f, ds5) { Pausa = 0 };
                Check(Throws(c.Preparar) && !c.Listo && !f.Ordenes.Any(o => o.StartsWith("82") || o.StartsWith("90") || o.StartsWith("A0")), "no calibra un clon" + n);
                f = new SonyFalso { Ds5 = ds5, Abierta = true }; c = new Calibrador(f, ds5) { Pausa = 0 };
                c.Preparar(); Check(!f.Abierta, "protege la memoria antes de empezar" + n);
            }
            var g = new SonyFalso { Ds5 = true }; var antes = g.Ajuste; var k = new Calibrador(g, true) { Pausa = 0 };
            k.Preparar(); g.Ajuste = new byte[24]; k.Deshacer(); Check(g.Ajuste.SequenceEqual(antes), "deshacer devuelve los valores del DualSense");
            Check(Throws(new Calibrador(new SonyFalso { Ds5 = true, Fecha = "Jul  4 2021" }, true) { Pausa = 0 }.Preparar) && Throws(new Calibrador(new SonyFalso { Ds5 = true, Fecha = "Jan 29 2099" }, true) { Pausa = 0 }.Preparar), "rechaza programa antiguo o fecha imposible");
        }

        // ---------------------------------------------------------------- actualizacion
        static string Version(string tag, byte[] zip, string extra = "", string url = null)
        {
            return "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":true" + extra + ",\"assets\":[{\"browser_download_url\":\"" + (url ?? Actualizador.Pagina + "/download/" + tag + "/ConsoleRepairToolkit.zip")
                + "\",\"digest\":\"sha256:" + Uf2.Sha(zip).ToLowerInvariant() + "\"}]}";
        }

        static byte[] Zip(string nombre, byte[] datos)
        {
            using (var m = new MemoryStream())
            {
                using (var z = new System.IO.Compression.ZipArchive(m, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    using (var s = z.CreateEntry("README.md").Open()) s.WriteByte(65);
                    using (var s = z.CreateEntry(nombre).Open()) s.Write(datos, 0, datos.Length);
                }
                return m.ToArray();
            }
        }

        static byte[] Programa(string nombre, string version, string dir)
        {
            var f = nombre + "-" + version + ".exe";
            var a = AppDomain.CurrentDomain.DefineDynamicAssembly(new System.Reflection.AssemblyName(nombre) { Version = new Version(version) }, System.Reflection.Emit.AssemblyBuilderAccess.Save, dir);
            a.Save(f);
            var b = File.ReadAllBytes(Path.Combine(dir, f)); File.Delete(Path.Combine(dir, f));
            return b;
        }

        static string Aparte(string dir)
        {
            var d = Path.Combine(dir, "actualizar");
            if (Directory.Exists(d)) Directory.Delete(d, true);
            Directory.CreateDirectory(d);
            return d;
        }

        static void Versiones(string dir)
        {
            var d = Aparte(dir); var exe = Path.Combine(d, "Mi app.exe");
            var ya = new Version(1, 7, 0); var bueno = Programa("ConsoleRepairToolkit", "1.10.0.0", d); var zip = Zip("carpeta/ConsoleRepairToolkit.exe", bueno);
            Func<string, Novedad> elegir = j => Actualizador.Elegir("[" + j + "]", ya);
            var n = elegir(Version("v1.8.0-beta", zip) + "," + Version("v1.10.0-beta", zip) + "," + Version("v1.9.0", zip));
            Check(n != null && n.Version == new Version(1, 10, 0) && Actualizador.Texto(n.Version) == "1.10" && Actualizador.Texto(new Version(1, 6, 1)) == "1.6.1", "elige la version mas alta (1.10 > 1.9)");
            Check(elegir(Version("v1.7.0-beta", zip) + "," + Version("v1.6.0-beta", zip)) == null && elegir("") == null, "no ofrece la misma ni una anterior");
            Check(elegir(Version("v1.9.0", zip).Replace("\"draft\":false", "\"draft\":true")) == null && elegir(Version("v1.9.0", zip, "", "https://example.com/ConsoleRepairToolkit.zip")) == null
                && elegir(Version("v1.9.0", zip).Replace("sha256:", "md5:")) == null && elegir(Version("prueba", zip)) == null, "ignora borradores, otros sitios y archivos sin huella");
            Check(new[] { "ConsoleRepair-Toolkit", "Otro.nombre" }.All(r => elegir(Version("v1.9.0", zip, "", "https://github.com/NosabeYT1/" + r + "/releases/download/v1.9.0/a.zip")) != null)
                && new[] { "https://github.com/otra/ConsoleRepair-Toolkit/releases/download/v1.9.0/a.zip", "https://github.com/NosabeYT1/a/b/releases/download/v1.9.0/a.zip", "https://github.com.example.com/NosabeYT1/a/releases/download/v1.9.0/a.zip", "http://github.com/NosabeYT1/a/releases/download/v1.9.0/a.zip" }.All(u => elegir(Version("v1.9.0", zip, "", u)) == null), "sigue funcionando si el repositorio cambia de nombre, pero no de cuenta");
            Check(Throws(() => Actualizador.Elegir("<html>", ya)) && Throws(() => Actualizador.Elegir("{\"message\":\"limite\"}", ya)), "respuesta rara de GitHub");

            var viejo = Encoding.ASCII.GetBytes("viejo"); File.WriteAllBytes(exe, viejo);
            var malo = (byte[])zip.Clone(); malo[malo.Length / 2] ^= 1;
            Check(Throws(() => Actualizador.Extraer(malo, n)), "rechaza una descarga alterada");
            var sin = Zip("leeme.txt", bueno); Check(Throws(() => Actualizador.Extraer(sin, new Novedad { Version = n.Version, Huella = Uf2.Sha(sin) })), "rechaza un zip sin el programa");
            var otro = Zip("Otro nombre.exe", bueno); Check(Actualizador.Extraer(otro, new Novedad { Version = n.Version, Huella = Uf2.Sha(otro) }).SequenceEqual(bueno), "el programa puede cambiar de nombre");
            foreach (var p in new[] { Encoding.ASCII.GetBytes("no es un programa"), Programa("Otro", "1.9.0.0", d), Programa("ConsoleRepairToolkit", "1.6.0.0", d) })
                Check(Throws(() => Actualizador.Instalar(p, n, exe)) && File.ReadAllBytes(exe).SequenceEqual(viejo) && Directory.GetFiles(d).Length == 1, "no instala otra cosa ni otra version");
            Check(Actualizador.Extraer(zip, n).SequenceEqual(bueno), "saca el programa del zip");
            Actualizador.Instalar(bueno, n, exe);
            Check(File.ReadAllBytes(exe).SequenceEqual(bueno) && File.ReadAllBytes(exe + ".anterior").SequenceEqual(viejo), "instala y conserva la anterior");
            Actualizador.Revertir(exe); Check(File.ReadAllBytes(exe).SequenceEqual(viejo) && Directory.GetFiles(d).Length == 1, "puede volver a la anterior");
            using (File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.None)) Check(Throws(() => Actualizador.Instalar(bueno, n, exe)), "avisa si no puede reemplazarlo");
            Check(File.ReadAllBytes(exe).SequenceEqual(viejo) && Directory.GetFiles(d).Length == 1, "y deja todo como estaba");
        }

        static void VentanaVersion(string dir)
        {
            var d = Aparte(dir); var exe = Path.Combine(d, "ConsoleRepairToolkit.exe"); var viejo = Encoding.ASCII.GetBytes("viejo");
            var programa = Programa("ConsoleRepairToolkit", "9.8.0.0", d); var zip = Zip("ConsoleRepairToolkit.exe", programa);
            foreach (var ingles in new[] { false, true })
            {
                string l = ingles ? "en-" : "", lista = "[]"; bool sinRed = false, corte = false, noAbre = false, cerrada = false; var pedidos = new List<string>(); string lanzado = null;
                File.WriteAllBytes(exe, viejo); File.Delete(exe + ".anterior");
                var v = new Ventana { Animar = false, Programa = exe };
                v.Red = async u =>
                {
                    pedidos.Add(u); await Task.Yield();
                    if (sinRed || (corte && u != Actualizador.Lista)) throw new System.Net.WebException("sin red");
                    return u == Actualizador.Lista ? Encoding.UTF8.GetBytes(lista) : zip;
                };
                v.Lanzar = x => { if (noAbre) throw new System.ComponentModel.Win32Exception(5); lanzado = x; };
                v.Win.Closed += (s, e) => cerrada = true;
                v.Win.Show(); Boton(v, ingles ? "idiomaEn" : "idiomaEs"); v.Win.Width = v.Win.MinWidth; v.Win.Height = v.Win.MinHeight; Turno(v);
                var boton = (System.Windows.Controls.Button)v.Win.FindName("version");
                Check((string)boton.Content == "v" + Actualizador.Texto(Actualizador.Actual), "muestra la version");
                Boton(v, "version"); EsperarAviso(v, Idioma.T("Ya tienes la última versión"), "sin version nueva"); if (ingles) SinEspanol(v, "sin version nueva"); Boton(v, "avisoSi"); Turno(v);
                sinRed = true; Boton(v, "version"); EsperarAviso(v, Idioma.T("No se pudo buscar"), "sin internet lo dice"); if (ingles) SinEspanol(v, "sin internet"); Boton(v, "avisoSi"); Turno(v);
                v.BuscarVersion(false); Turno(v); Turno(v); Check(!Visible(v, "velo"), "al abrir sin internet no molesta"); sinRed = false;

                lista = "[" + Version("v9.8.0-beta", zip) + "]"; pedidos.Clear(); v.BuscarVersion(false);
                EsperarQue(v, () => ((string)boton.Content).Contains("9.8"), "al abrir marca la version nueva"); Check(!Visible(v, "velo") && pedidos.Count == 1, "pero no descarga nada sola");
                Foto(v, Path.Combine(dir, l + "version.png")); if (ingles) SinEspanol(v, "boton de version");
                Boton(v, "version"); EsperarAviso(v, Idioma.T("Versión nueva: ") + "9.8", "pregunta antes de actualizar"); Foto(v, Path.Combine(dir, l + "version-aviso.png")); if (ingles) SinEspanol(v, "aviso de version");
                Boton(v, "avisoNo"); Turno(v); Check(pedidos.Count == 1 && File.ReadAllBytes(exe).SequenceEqual(viejo), "si dice que no, no hace nada");
                corte = true; Boton(v, "version"); EsperarAviso(v, Idioma.T("Versión nueva: ") + "9.8", "otra vez"); Boton(v, "avisoSi"); EsperarAviso(v, Idioma.T("No se pudo actualizar"), "descarga cortada"); if (ingles) SinEspanol(v, "descarga cortada");
                Boton(v, "avisoNo"); Turno(v); Check(File.ReadAllBytes(exe).SequenceEqual(viejo) && !cerrada, "sigue la anterior"); corte = false;
                noAbre = true; Boton(v, "version"); EsperarAviso(v, Idioma.T("Versión nueva: ") + "9.8", "otra vez"); Boton(v, "avisoSi"); EsperarAviso(v, Idioma.T("No se pudo actualizar"), "Windows no la abre"); Boton(v, "avisoNo"); Turno(v);
                Check(File.ReadAllBytes(exe).SequenceEqual(viejo) && !cerrada, "vuelve la anterior"); noAbre = false;
                Boton(v, "version"); EsperarAviso(v, Idioma.T("Versión nueva: ") + "9.8", "acepta"); Boton(v, "avisoSi"); EsperarQue(v, () => cerrada, "se cierra para reiniciar");
                Check(lanzado == exe && File.ReadAllBytes(exe).SequenceEqual(programa) && File.Exists(exe + ".anterior"), "abre la version nueva");
            }
            Check(Task.Run(() => Actualizador.Limpiar(exe)).Wait(5000) && !File.Exists(exe + ".anterior"), "la nueva borra el respaldo");
            Idioma.Ingles = false;
            File.WriteAllText(Path.Combine(Carpeta.Ruta, "idioma.txt"), "es");
        }

        static string Texto(Ventana v, string n) { return ((System.Windows.Controls.TextBlock)v.Win.FindName(n)).Text; }
        static bool Activo(Ventana v, string n) { var b = (System.Windows.Controls.Button)v.Win.FindName(n); return b.IsVisible && b.IsEnabled; }
        static void EsperarQue(Ventana v, Func<bool> listo, string que)
        {
            var fin = DateTime.UtcNow.AddSeconds(6);
            while (!listo() && DateTime.UtcNow < fin) Turno(v);
            Check(listo(), que);
        }

        static void VentanaMandos(string dir)
        {
            foreach (var ingles in new[] { false, true })
            {
                string l = ingles ? "en-" : "";
                var v = new Ventana { Animar = false };
                v.Win.Show(); Boton(v, ingles ? "idiomaEn" : "idiomaEs");
                var conectados = new List<InfoMando>();
                v.Probador.Buscar = () => { lock (conectados) return conectados.ToList(); };
                v.Probador.Pausa = 0;
                v.Win.Width = v.Win.MinWidth; v.Win.Height = v.Win.MinHeight;
                Boton(v, "mandos"); Turno(v);
                Check(v.Probador.Abierta && Visible(v, "mandoVacio") && !Visible(v, "mandoCuerpo"), "sin mandos pide conectar uno");
                Foto(v, Path.Combine(dir, l + "mando-vacio.png")); if (ingles) SinEspanol(v, "mandos sin conectar");

                var falso = new SonyFalso { Ds5 = true };
                var ds = new MandoSimulado("DualSense", true) { Falso = falso }; var xb = new MandoSimulado("Xbox 1", false);
                lock (conectados) { conectados.Add(new InfoMando { Id = "a", Nombre = "DualSense", Abrir = () => ds }); conectados.Add(new InfoMando { Id = "b", Nombre = "Xbox 1", Abrir = () => xb }); }
                EsperarQue(v, () => Visible(v, "mandoCuerpo"), "detecta el mando al conectarlo");
                ds.Pon(new EstadoMando { LX = 0.02, RX = 0.12 }, 0); ds.Pon(new EstadoMando { LX = 0.02, RX = 0.12 }, 1000);
                Girar((x, y) => ds.Pon(new EstadoMando { LX = x, LY = y, RX = x / 0.92 * 0.99, RY = Math.Max(y, -0.75) }, 1100), 0.92, 0);
                ds.Pon(new EstadoMando { LX = 0.5, LY = -0.6, RX = -0.3, RY = 0.2, L2 = 1, R2 = 0.4, Botones = Tecla.Sur | Tecla.L2 }, 1200);
                ds.Pon(new EstadoMando { LX = 0.5, LY = -0.6, RX = -0.3, RY = 0.2, L2 = 0.7, R2 = 0.4, Botones = Tecla.L1 }, 1210);
                v.Probador.Pintar();
                Check(v.Probador.Medida("IzqError").Contains("8.0") && v.Probador.Medida("IzqDesvio").Contains("2.00") && v.Probador.Medida("DerDesvio").Contains(Idioma.T("desviado")) && v.Probador.Medida("DerAlcance").Contains("75.0 % ↑"), "circularidad y centro en pantalla");
                Check(Texto(v, "mandoCuenta").Contains("3 / 19") && Texto(v, "mandoL2Max").Contains("100 %") && Texto(v, "mandoL2Valor") == "70 %", "cuenta botones y recuerda el maximo del gatillo");
                Foto(v, Path.Combine(dir, l + "mando.png")); if (ingles) SinEspanol(v, "mando");
                Check(!Activo(v, "mandoGuardar") && !Activo(v, "mandoDeshacer") && Activo(v, "mandoCentro"), "no deja guardar sin calibrar");

                // DualSense Edge: el que mas botones tiene, en la ventana mas pequena
                var edge = new MandoSimulado("DualSense Edge", true) { Edge = true, Pid = 0x0DF2 };
                lock (conectados) conectados.Insert(0, new InfoMando { Id = "e", Nombre = "DualSense Edge", Abrir = () => edge });
                EsperarQue(v, () => ((System.Windows.Controls.WrapPanel)v.Win.FindName("mandoLista")).Children.Count == 3, "aparece el Edge");
                ((System.Windows.Controls.RadioButton)((System.Windows.Controls.WrapPanel)v.Win.FindName("mandoLista")).Children[0]).IsChecked = true;
                for (int i = 0; i < 400; i++) edge.Pon(new EstadoMando { LX = 0.00392 * (i % 3), LY = 0.00392, RX = 0.00392, RY = -0.03 * (i % 2), Bateria = 75 }, i * 4);
                for (int i = 0; i < 960; i++) { double a = i * Math.PI / 480, r = 1.02 + 0.08 * Math.Cos(4 * a + 3.14) + 0.03 * Math.Sin(9 * a), q = 1 + 0.09 * Math.Sin(5 * a); edge.Pon(new EstadoMando { LX = r * Math.Cos(a), LY = r * Math.Sin(a), RX = q * Math.Cos(a), RY = q * Math.Sin(a), Bateria = 75 }, 1600 + i * 4); }
                edge.Pon(new EstadoMando { LX = 0.00392, LY = 0.00392, RX = 0.00392, RY = 0.00392, Bateria = 75 }, 5444); v.Probador.Pintar();
                Check(v.Probador.Medida("Pid").Contains("0DF2") && v.Probador.Medida("Hz").Contains("250") && v.Probador.Medida("Bateria").Contains("75 %") && !Visible(v, "mandoCentro"), "ficha tecnica del Edge");
                var tabla = (FrameworkElement)v.Win.FindName("mandoFicha"); var pie = (FrameworkElement)v.Win.FindName("mandoPie"); Turno(v);
                Check(tabla.TranslatePoint(new Point(0, tabla.ActualHeight), v.Win).Y <= pie.TranslatePoint(new Point(0, 0), v.Win).Y, "la ficha cabe en la ventana minima");
                foreach (var g in new[] { "mandoIzqDatos", "mandoDerDatos" }) { var q = (FrameworkElement)v.Win.FindName(g); Check(q.TranslatePoint(new Point(0, q.ActualHeight), v.Win).Y <= pie.TranslatePoint(new Point(0, 0), v.Win).Y, "las medidas caben en la ventana minima"); }
                Foto(v, Path.Combine(dir, l + "mando-edge.png")); v.Win.Width = 1500; v.Win.Height = 960; Turno(v); v.Probador.Pintar(); Foto(v, Path.Combine(dir, l + "mando-grande.png")); v.Win.Width = v.Win.MinWidth; v.Win.Height = v.Win.MinHeight; Turno(v); if (ingles) SinEspanol(v, "mando Edge");
                lock (conectados) conectados.RemoveAt(0); edge.Desconectar(); EsperarQue(v, () => Texto(v, "mandoCuenta").Contains("/ 19"), "vuelve al DualSense");

                // Cada motor por separado
                Check(Visible(v, "mandoLados") && !Visible(v, "mandoMotores"), "DualSense: tipo y lado por separado");
                foreach (var n in new[] { "GI", "GD", "GA", "PI", "PD", "PA" }) { Boton(v, "lado" + n); Check(!Activo(v, "ladoGI") && !Activo(v, "ladoPA"), "una vibracion a la vez"); EsperarQue(v, () => Activo(v, "ladoGI"), "termina " + n); }
                Check(string.Join(" ", ds.Motores) == "Gi- G-d Gid Pi- P-d Pid", "cada vibracion en cada lado: " + string.Join(" ", ds.Motores));
                ds.Responde = Pulso.SinAudio; Boton(v, "ladoGD"); EsperarAviso(v, Idioma.T("No se pudo vibrar ese lado"), "sin salida de audio"); if (ingles) SinEspanol(v, "sin audio"); Foto(v, Path.Combine(dir, l + "mando-sin-audio.png")); Boton(v, "avisoSi"); Turno(v);
                ds.Responde = Pulso.VolumenBajo; Boton(v, "ladoGD"); EsperarAviso(v, Idioma.T("La vibración puede sentirse débil"), "volumen bajo"); if (ingles) SinEspanol(v, "volumen bajo"); Boton(v, "avisoSi"); Turno(v);
                Boton(v, "ladoGD"); EsperarQue(v, () => Activo(v, "ladoGI"), "otra vez"); Turno(v); Check(((UIElement)v.Win.FindName("velo")).Visibility != Visibility.Visible, "avisa del volumen una sola vez"); ds.Responde = Pulso.Bien;

                // Por Bluetooth: aviso, botones en gris y paso solo al del cable cuando se conecta
                var bt = new MandoSimulado("DualSense", true) { Usb = false, Falso = new SonyFalso { Ds5 = true } };
                var lm = (System.Windows.Controls.WrapPanel)v.Win.FindName("mandoLista"); Func<string, bool> gris = n => Visible(v, n) && !Activo(v, n);
                lock (conectados) { conectados.Clear(); conectados.Add(new InfoMando { Id = "x", Nombre = "Xbox 1", Abrir = () => xb }); conectados.Add(new InfoMando { Id = "t", Nombre = "DualSense", Abrir = () => bt }); }
                EsperarQue(v, () => lm.Children.Count == 2 && Visible(v, "mandoXbox"), "Xbox elegido"); Check(!Visible(v, "mandoCable") && !Visible(v, "mandoCentro"), "Xbox sin aviso del cable");
                ((System.Windows.Controls.RadioButton)lm.Children[1]).IsChecked = true; bt.Pon(new EstadoMando { LX = 0.02 }, 0); v.Probador.Pintar(); Turno(v);
                Check(Visible(v, "mandoCable") && !Visible(v, "mandoNota") && gris("mandoCentro") && gris("mandoRecorrido"), "por Bluetooth avisa del cable y no deja calibrar"); Check(!Visible(v, "mandoMotores") && !Visible(v, "mandoLados"), "sin vibracion por Bluetooth");
                foreach (var g in new[] { "mandoFicha", "mandoIzqDatos", "mandoDerDatos" }) { var q = (FrameworkElement)v.Win.FindName(g); Check(q.TranslatePoint(new Point(0, q.ActualHeight), v.Win).Y <= pie.TranslatePoint(new Point(0, 0), v.Win).Y, "con el aviso todo cabe en la ventana minima"); }
                Foto(v, Path.Combine(dir, l + "mando-bluetooth.png")); if (ingles) SinEspanol(v, "aviso del cable");
                lock (conectados) conectados.Add(new InfoMando { Id = "a", Nombre = "DualSense", Cable = true, Abrir = () => ds });
                EsperarQue(v, () => Activo(v, "mandoCentro"), "al conectar el cable pasa a ese mando"); Check(!Visible(v, "mandoCable") && Visible(v, "mandoNota") && bt.Cerrado, "sin aviso por cable");
                var edgeBt = new MandoSimulado("DualSense Edge", true) { Edge = true, Pid = 0x0DF2, Usb = false };
                lock (conectados) { conectados.Clear(); conectados.Add(new InfoMando { Id = "f", Nombre = "DualSense Edge", Abrir = () => edgeBt }); } EsperarQue(v, () => Texto(v, "mandoCuenta").Contains("/ 23"), "Edge por Bluetooth");
                Check(!Visible(v, "mandoCable") && !Visible(v, "mandoCentro") && Texto(v, "mandoNota").Contains("Edge"), "al Edge no le pide cable");
                lock (conectados) { conectados.Clear(); conectados.Add(new InfoMando { Id = "x", Nombre = "Xbox 1", Abrir = () => xb }); conectados.Add(new InfoMando { Id = "a", Nombre = "DualSense", Cable = true, Abrir = () => ds }); }
                EsperarQue(v, () => Activo(v, "mandoCentro"), "prefiere el de PlayStation por cable"); lock (conectados) conectados.Reverse(); EsperarQue(v, () => ((System.Windows.Controls.RadioButton)lm.Children[0]).Content as string == "DualSense", "orden");
                var onda = Haptica.Onda(60, 0.5, 0, 1000); Func<int, int> pico = c => Enumerable.Range(0, onda.Length / 8).Max(i => Math.Abs((int)BitConverter.ToInt16(onda, i * 8 + c * 2)));
                Check(onda.Length == 384000 && pico(0) == 0 && pico(1) == 0 && Math.Abs(pico(2) - 16383) < 5 && pico(3) == 0, "la onda solo mueve el lado izquierdo, sin sonido");
                onda = Haptica.Onda(170, 0, 0.5, 1000); Check(pico(0) + pico(1) + pico(2) == 0 && Math.Abs(pico(3) - 16383) < 5, "y solo el derecho");
                Check(BitConverter.ToString(MandoSony.Vibracion(true, true, false)) == "02-03-00-00-A0" && BitConverter.ToString(MandoSony.Vibracion(true, false, true)) == "02-03-00-A0-00", "motores del DualSense");
                Check(BitConverter.ToString(MandoSony.Vibracion(false, true, false)) == "05-01-00-00-00-A0" && BitConverter.ToString(MandoSony.Vibracion(false, false, true)) == "05-01-00-00-A0-00", "motores del DualShock 4");
                Check(new InfoHid { Ruta = @"\\?\hid#{00001124-0000-1000-8000-00805F9B34FB}_vid&0002054c_pid&0ce6#b&1" }.PorBluetooth && !new InfoHid { Ruta = @"\\?\hid#vid_054c&pid_0ce6&mi_03#8&1" }.PorBluetooth, "distingue cable de Bluetooth");

                // Centro
                Boton(v, "mandoCentro"); EsperarAviso(v, Idioma.T("Calibrar el centro"), "explica la calibracion"); Foto(v, Path.Combine(dir, l + "mando-aviso.png")); if (ingles) SinEspanol(v, "aviso de calibracion");
                Check(falso.Ordenes.Count == 0, "no envia nada antes de confirmar"); Boton(v, "avisoSi");
                EsperarQue(v, () => Texto(v, "mandoPasoTitulo").Contains("1 / 4") && Activo(v, "mandoSeguir"), "primer paso del centro");
                Foto(v, Path.Combine(dir, l + "mando-centro.png")); if (ingles) SinEspanol(v, "paso del centro");
                ds.Pon(new EstadoMando { LX = -0.72, LY = -0.7, RX = 0.7, RY = 0.7 }, 1300); v.Probador.Pintar();
                Check(v.Probador.ErrorIzq == Idioma.T("Suéltalo") && v.Probador.ErrorDer == "", "la guia ve cada stick por separado");
                Foto(v, Path.Combine(dir, l + "mando-guia.png")); if (ingles) SinEspanol(v, "guia del centro");
                ds.Pon(new EstadoMando { LX = 0.02, RX = -0.7, RY = -0.7 }, 1310); v.Probador.Pintar();
                Check(v.Probador.ErrorIzq == Idioma.T("Listo") && v.Probador.ErrorDer == Idioma.T("Suéltalo"), "pide soltarlo y luego marca listo");
                Boton(v, "cerrarMando"); Turno(v); Check(v.Probador.Abierta, "no se cierra a mitad de la calibracion");
                Boton(v, "mandoSeguir"); EsperarQue(v, () => Texto(v, "mandoPasoTexto") == Idioma.T("Suelta los dos sticks y vuelve a pulsar «Seguir»."), "no mide con el stick apretado");
                Check(!falso.Ordenes.Contains("82:030101"), "sin muestra todavia"); foreach (var t in new[] { 2000, 2300 }) ds.Pon(new EstadoMando(), t);
                Boton(v, "mandoSeguir"); EsperarQue(v, () => Texto(v, "mandoPasoTexto").StartsWith(Idioma.T("Los sticks todavía se mueven. No los toques y vuelve a pulsar «Seguir». Si sigue saliendo sin tocarlos, el stick está gastado.")), "no mide si aun se mueven");
                Check(!falso.Ordenes.Contains("82:030101"), "sin muestra en movimiento"); foreach (var t in new[] { 2700, 2900, 3200 }) ds.Pon(new EstadoMando(), t);
                Boton(v, "mandoSeguir");
                for (int i = 2; i <= 4; i++) { string t = i + " / 4"; EsperarQue(v, () => Texto(v, "mandoPasoTitulo").Contains(t) && Activo(v, "mandoSeguir"), "paso " + t); Boton(v, "mandoSeguir"); }
                EsperarQue(v, () => !v.Probador.Ocupado, "termina el centro");
                Check(falso.Ordenes.Count(o => o == "82:030101") == 4 && falso.Ordenes.Last() == "82:020101" && !falso.Ordenes.Any(o => o.StartsWith("80:0302")), "cuatro muestras y nada guardado");
                Check(Activo(v, "mandoGuardar") && Activo(v, "mandoDeshacer"), "ofrece guardar o deshacer"); Foto(v, Path.Combine(dir, l + "mando-pendiente.png")); if (ingles) SinEspanol(v, "calibracion sin guardar");
                Boton(v, "cerrarMando"); EsperarAviso(v, Idioma.T("¿Cerrar sin guardar la calibración?"), "avisa al cerrar sin guardar"); Boton(v, "avisoNo"); Turno(v); Check(v.Probador.Abierta, "se queda si no quiere perderla");
                Boton(v, "mandoGuardar"); EsperarAviso(v, Idioma.T("¿Guardar la calibración en el mando?"), "confirma antes de guardar"); Check(!falso.Ordenes.Any(o => o.StartsWith("80:0302")), "no guarda sin confirmar");
                if (ingles) SinEspanol(v, "guardar"); Boton(v, "avisoSi"); EsperarAviso(v, Idioma.T("Calibración guardada"), "guarda en el mando"); Boton(v, "avisoSi"); Turno(v);
                Check(falso.Ordenes.Contains("80:03026532400C") && !falso.Abierta && !Activo(v, "mandoGuardar") && Activo(v, "mandoDeshacer"), "guardado, protegido y con deshacer");
                var original = Enumerable.Range(1, 24).Select(x => (byte)x).ToArray(); falso.Ajuste = new byte[24];
                Boton(v, "mandoDeshacer"); EsperarQue(v, () => !v.Probador.Ocupado, "deshacer termina"); Check(falso.Ajuste.SequenceEqual(original) && Activo(v, "mandoGuardar"), "deshacer devuelve lo anterior y deja guardarlo");

                // Recorrido: hacen falta cuatro vueltas de cada stick
                Boton(v, "mandoRecorrido"); EsperarAviso(v, Idioma.T("Calibrar el recorrido"), "explica el recorrido"); Boton(v, "avisoSi");
                EsperarQue(v, () => falso.Ordenes.Last() == "82:010102" && Texto(v, "mandoPasoTexto").Contains("0 / 4"), "empieza el recorrido"); Check(!Activo(v, "mandoSeguir"), "no termina sin girar");
                for (int g = 1; g <= 4; g++) { Girar((x, y) => ds.Pon(new EstadoMando { LX = x, LY = y, RX = x, RY = y }, 5000), 1, 0); v.Probador.Pintar(); if (g == 2) { for (int i = 0; i < 300; i++) { double a = i * Math.PI / 240; ds.Pon(new EstadoMando { LX = Math.Cos(a), LY = Math.Sin(a), RX = i < 90 ? Math.Cos(a) : 0, RY = i < 90 ? Math.Sin(a) : 0 }, 5000); } v.Probador.Pintar(); Check(v.Probador.ErrorIzq == "3 / 4", "el dibujo dice la vuelta"); Foto(v, Path.Combine(dir, l + "mando-recorrido.png")); if (ingles) SinEspanol(v, "recorrido"); } }
                Check(Activo(v, "mandoSeguir"), "cuatro vueltas permiten terminar"); Boton(v, "mandoSeguir"); EsperarQue(v, () => !v.Probador.Ocupado, "termina el recorrido");
                Check(falso.Ordenes.Last() == "82:020102", "recorrido enviado");

                // Cancelar reinicia el mando
                Boton(v, "mandoRecorrido"); EsperarAviso(v, Idioma.T("Calibrar el recorrido"), "repite el recorrido"); Boton(v, "avisoSi"); EsperarQue(v, () => Texto(v, "mandoPasoTexto").Contains("0 / 4"), "en marcha");
                Boton(v, "mandoCancelar"); EsperarAviso(v, Idioma.T("Calibración cancelada"), "cancelar"); if (ingles) SinEspanol(v, "cancelada"); Check(falso.SeReinicio && falso.Ordenes.Last() == "80:0101" && !Activo(v, "mandoGuardar"), "cancelar descarta los cambios"); Boton(v, "avisoSi");

                // Clon
                falso.Clon = true; lock (conectados) conectados.RemoveAt(0); ds.Desconectar(); EsperarQue(v, () => Texto(v, "mandoL2") == "LT", "al desconectarlo pasa al siguiente mando");
                Check(ds.Cerrado && Visible(v, "mandoXbox") && !Visible(v, "mandoCentro"), "Xbox: prueba y enlace oficial, sin calibracion propia");
                foreach (var m in new[] { "mandoGrande", "mandoPequeno", "mandoAmbos" }) { Boton(v, m); Check(!Activo(v, "mandoGrande") && !Activo(v, "mandoAmbos"), "un motor a la vez"); EsperarQue(v, () => Activo(v, m), "termina " + m); }
                Check(!Visible(v, "mandoLados") && string.Join(" ", xb.Motores) == "G- -- -P -- GP --", "Xbox: cada motor por separado: " + string.Join(" ", xb.Motores));
                xb.Pon(new EstadoMando { Botones = Tecla.Norte | Tecla.Menu1 }, 0); v.Probador.Pintar(); Foto(v, Path.Combine(dir, l + "mando-xbox.png")); if (ingles) SinEspanol(v, "mando Xbox");
                var clon = new MandoSimulado("DualShock 4", true) { Ds5 = false, Falso = new SonyFalso { Clon = true } };
                lock (conectados) { conectados.Clear(); conectados.Add(new InfoMando { Id = "c", Nombre = "DualShock 4", Abrir = () => clon }); } EsperarQue(v, () => Activo(v, "mandoCentro"), "cambia de mando");
                Boton(v, "mandoCentro"); EsperarAviso(v, Idioma.T("Calibrar el centro"), "clon: explica"); Boton(v, "avisoSi"); EsperarAviso(v, Idioma.T("No se pudo calibrar"), "clon: no se calibra"); if (ingles) SinEspanol(v, "clon"); Boton(v, "avisoSi");
                Boton(v, "cerrarMando"); Turno(v); Check(!v.Probador.Abierta && clon.Cerrado, "cierra y suelta el mando");
                v.Win.Close();
            }
            Idioma.Ingles = false;
            File.WriteAllText(Path.Combine(Carpeta.Ruta, "idioma.txt"), "es");
        }

        static void Autoprueba(string dir)
        {
            foreach (var ingles in new[] { false, true })
            {
                var v = new Ventana { Animar = false };
                v.Win.Show();
                Boton(v, ingles ? "idiomaEn" : "idiomaEs");
                v.AbrirLectura();
                Check(!Visible(v, "probar"), "sin Pico conectada no se ofrece la autoprueba");
                ((UIElement)v.Win.FindName("probar")).Visibility = Visibility.Visible;
                v.Win.Width = v.Win.MinWidth; v.Win.Height = v.Win.MinHeight;
                string l = ingles ? "en-" : "";
                Foto(v, Path.Combine(dir, l + "prueba-boton.png"));

                string manda = "";
                string[] contesta = { "#prueba abierto", "#error comando desconocido", null, "#prueba ok" };
                int n = 0;
                v.PicoSimulada = s =>
                {
                    manda += s + ";";
                    var r = contesta[n++];
                    if (r != null) v.Win.Dispatcher.BeginInvoke(new Action(() => { v.Received(r); if (r[1] == 'p') { v.Received("#linea esperando"); v.Received("#modo ps5"); } }));
                };
                Boton(v, "probar");
                EsperarAviso(v, Idioma.T("Probar la Pico y los cables"), "la autoprueba explica los pasos");
                Check(manda == "", "no envia nada antes de confirmar");
                Foto(v, Path.Combine(dir, l + "prueba-pasos.png")); if (ingles) SinEspanol(v, "autoprueba");
                Boton(v, "avisoSi"); EsperarAviso(v, Idioma.T("GP0 y GP1 no están unidos"), "cable suelto");
                Foto(v, Path.Combine(dir, l + "prueba-abierto.png")); if (ingles) SinEspanol(v, "cable suelto");
                Boton(v, "avisoSi"); EsperarAviso(v, Idioma.T("La Pico tiene un programa anterior"), "firmware anterior");
                Boton(v, "avisoSi"); EsperarAviso(v, Idioma.T("La Pico no contestó"), "Pico muda");
                Boton(v, "avisoSi"); EsperarAviso(v, Idioma.T("La Pico y los cables funcionan"), "autoprueba correcta");
                Foto(v, Path.Combine(dir, l + "prueba-ok.png")); if (ingles) SinEspanol(v, "autoprueba correcta");
                Boton(v, "avisoSi"); Turno(v);
                Check(!Visible(v, "velo") && manda == "!test;!test;!test;!test;", "la autoprueba termina y se puede repetir");
                v.Avisar("x", "y", "z", true);
                Check((string)((System.Windows.Controls.Button)v.Win.FindName("avisoNo")).Content == Idioma.T("Cancelar"), "los demas avisos conservan Cancelar");
                Boton(v, "avisoNo");
                v.PicoSimulada = null;
                v.Win.Close();
            }
            // Cada resultado que puede mandar el firmware tiene su propia explicacion.
            var titulos = new HashSet<string>();
            string t, x;
            foreach (Match m in Regex.Matches(File.ReadAllText("firmware\\main.py"), "return \"([a-z]+)\"(?: if [a-z_()]+ else \"([a-z]+)\")?"))
                foreach (var r in new[] { m.Groups[1].Value, m.Groups[2].Value }.Where(s => s.Length > 0 && s != "ps"))
                    { Check(Ventana.Diagnostico(r, out t, out x) == (r == "ok"), "resultado " + r); titulos.Add(t); }
            Ventana.Diagnostico(null, out t, out x);
            Check(titulos.Count == 6 && !titulos.Contains(t), "un texto por resultado");
            Idioma.Ingles = false;
            File.WriteAllText(Path.Combine(Carpeta.Ruta, "idioma.txt"), "es");
        }

        static void Capturas(string dir, string parte)
        {
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            if (parte != "1") { VentanaMandos(dir); VentanaVersion(dir); }
            if (parte == "2") return;
            Idiomas(dir);
            Autoprueba(dir);
            VentanaHdmi(dir);
            var v = new Ventana { Animar = false };
            v.Win.Show(); v.AbrirLectura();
            v.Db.LoadPs5("<errorCodes><errorCode><ErrorCode>80050000</ErrorCode><Description>Ejemplo: fallo en el regulador del APU. Revisa cortos en los condensadores del lado del APU.</Description></errorCode></errorCodes>");
            v.CambiarModo(0); Foto(v, Path.Combine(dir, "ps5.png"));
            v.Agregar(new Fila { Cuando = "errlog 0", Tipo = "Registro", Codigo = "80050000", Texto = v.Db.LookupPs5("80050000") });
            v.Agregar(new Fila { Cuando = "errlog 1", Tipo = "Registro", Codigo = "80C00140", Texto = v.Db.LookupPs5("80C00140") });
            Foto(v, Path.Combine(dir, "ps5-datos.png"));
            using (var w = new System.Net.WebClient { Encoding = Encoding.UTF8 })
            {
                w.Headers["User-Agent"] = "ConsoleRepairToolkit/1.7"; var x = w.DownloadString(ErrorDb.XboxUrl);
                w.Headers["User-Agent"] = "ConsoleRepairToolkit/1.7"; var p = w.DownloadString(ErrorDb.Ps5Url);
                v.Db.LoadXbox(x); v.Db.LoadPs5(p);
            }
            Console.WriteLine("listas reales: PS5 " + v.Db.Ps5Count + ", Xbox " + v.Db.XboxCount);
            v.CambiarModo(1);
            foreach (var l in new[] { "P,SMC,EB46,0", "P,SMC,E001,1200", "P,CPU,21,90", "P,OS,80070002,5000" }) v.Received(l);
            Foto(v, Path.Combine(dir, "xbox.png"));
            SinConexion(v);
            v.AbrirPuntos(); Esperar(v, "Series X"); Foto(v, Path.Combine(dir, "puntos-x.png")); Boton(v, "fotoTodo"); Foto(v, Path.Combine(dir, "puntos-x-todo.png"));
            var vista = ((System.Windows.Controls.Image)v.Win.FindName("foto")).RenderTransform;
            double antes = vista.Value.M11; Boton(v, "fotoMas"); double mas = vista.Value.M11; Boton(v, "fotoMenos");
            Check(mas > antes * 1.3 && Math.Abs(vista.Value.M11 - antes) < 0.001, "botones de zoom");
            ((UIElement)v.Win.FindName("lienzo")).RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, 120) { RoutedEvent = UIElement.MouseWheelEvent });
            Check(vista.Value.M11 > antes * 1.1, "zoom con la rueda");
            Boton(v, "fotoPuntos"); Check(vista.Value.M11 > 1, "volver a los puntos");
            v.CambiarModo(2); v.AbrirPuntos(); Esperar(v, "Series S"); Foto(v, Path.Combine(dir, "puntos-s.png")); Boton(v, "fotoTodo"); Foto(v, Path.Combine(dir, "puntos-s-todo.png"));
            v.CambiarModo(0); v.AbrirPuntos();
            var tabs = (System.Windows.Controls.StackPanel)v.Win.FindName("pestanas");
            Check(tabs.Children.Count == 4 && Placa.Todas.All(p => p.Xbox == (p.Modelos == null)), "cada placa de PS5 dice sus modelos CFI");
            for (int i = 0; i < tabs.Children.Count; i++)
            {
                ((System.Windows.Controls.RadioButton)tabs.Children[i]).IsChecked = true;
                Esperar(v, Placa.Todas.Where(x => !x.Xbox).ElementAt(i).Nombre);
                Foto(v, Path.Combine(dir, "puntos-ps5-" + i + ".png"));
            }
            double w0 = v.Win.Width, h0 = v.Win.Height;
            v.Win.Width = v.Win.MinWidth; v.Win.Height = v.Win.MinHeight; ((System.Windows.Controls.RadioButton)tabs.Children[0]).IsChecked = true; Esperar(v, "EDM-010 / 020"); Foto(v, Path.Combine(dir, "puntos-minimo.png"));
            v.Win.Width = w0; v.Win.Height = h0;
            ((FrameworkElement)v.Win.FindName("puntos")).Visibility = Visibility.Collapsed;
            v.CambiarModo(3); Foto(v, Path.Combine(dir, "uart.png"));
            v.CambiarModo(0); v.Win.Width = v.Win.MinWidth; v.Win.Height = v.Win.MinHeight;
            v.Avisar("¿Borrar el historial de la PS5?", "Los errores guardados en la consola se pierden para siempre. Léelos y guarda el reporte antes.", "Borrar historial", true, true);
            Foto(v, Path.Combine(dir, "aviso.png"));
            v.Win.Close();
        }

        // Lo que la app guardaba junto al .exe pasa a la carpeta nueva; lo ajeno no se toca.
        static void Mudanza(string dir)
        {
            string raiz = Path.Combine(dir, "mudanza"), a = Path.Combine(raiz, "datos"), b = Path.Combine(raiz, "nueva");
            Func<string, string, string> pon = (d, n) => { Directory.CreateDirectory(d); var f = Path.Combine(d, n); File.WriteAllText(f, n == "idioma.txt" ? "en" : d); return f; };
            Func<string, string[]> hay = d => Directory.Exists(d) ? Directory.GetFileSystemEntries(d).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray() : new string[0];
            Action limpia = () => { if (Directory.Exists(raiz)) Directory.Delete(raiz, true); };
            var propios = new[] { "ps5.xml", "xbox.csv", "idioma.txt" }.Concat(Placa.Todas.Where(p => !p.Incluida).Select(p => p.Archivo)).Concat(Board.All.Select(x => x.Uf2Name)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();

            limpia(); Carpeta.Mudar(a, b); Check(!Directory.Exists(b), "sin carpeta vieja no hace nada");
            foreach (var n in propios) pon(a, n);
            Carpeta.Mudar(a, b); Check(hay(b).SequenceEqual(propios) && !Directory.Exists(a), "mueve todo y quita la carpeta vieja");
            pon(a, "idioma.txt"); pon(a, "ps5.xml"); pon(a, "mis notas.txt"); File.WriteAllText(Path.Combine(b, "idioma.txt"), "es"); File.WriteAllText(Path.Combine(b, "ps5.xml"), "actual");
            Carpeta.Mudar(a, b); Check(hay(a).SequenceEqual(new[] { "mis notas.txt" }), "conserva lo ajeno");
            Check(File.ReadAllText(Path.Combine(b, "idioma.txt")) == "es" && File.ReadAllText(Path.Combine(b, "ps5.xml")) == "actual", "no pisa lo nuevo");
            limpia(); pon(a, "ps5.xml"); Carpeta.Mudar(a, b); Check(hay(a).Length == 1 && !Directory.Exists(b), "no toca una carpeta datos que no es de la app");
            var id = pon(a, "idioma.txt");
            using (File.Open(Path.Combine(a, "ps5.xml"), FileMode.Open, FileAccess.Read, FileShare.None)) Carpeta.Mudar(a, b);
            Check(File.Exists(id), "si falla, queda para reintentar"); Carpeta.Mudar(a, b); Check(!Directory.Exists(a) && hay(b).Length == 2, "reintenta");
            limpia();
        }

        public static int Run(string[] args)
        {
            try
            {
                Check(Carpeta.Ruta.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) && Carpeta.Ruta.EndsWith("\\ConsoleRepairToolkit"), "guarda en AppData");
                Carpeta.Ruta = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "datos"); // las pruebas no tocan la carpeta real
                Directory.CreateDirectory(Carpeta.Ruta);
                Mudanza(args[0]);
                Traducciones();
                Marcas();
                MedidasHdmi();
                LecturaMandos();
                Calibraciones();
                Versiones(args[0]);
                Check(Ps5Log.ParseCode("OK 00000000 80C00140 1234 FF:3A") == "80C00140", "codigo PS5");
                Check(Ps5Log.ParseCode("OK 00000000 FFFFFFFF FFFFFFFF:00") == null, "ranura vacia");
                Check(Ps5Log.ParseCode("NG E0000003:4A") == null, "respuesta NG");
                Check(!Ps5Log.IsFinal("errlog 0:DB") && Ps5Log.IsFinal("NG E0000003:4A"), "eco ignorado");

                var db = new ErrorDb();
                Check(db.LookupPs5("80C00140").Contains("Descarga"), "aviso sin base");
                db.LoadXbox("\"Console\",\"Type\",\"Code\",\"Bitmask\",\"IsError\",\"Name\",\"Description\"\n" +
                    "\"XOP\",\"SMC\",\"0xE001\",0xFFFF,1,\"V12_ONE\",\"a, \"\"b\"\"\"\n\"XSS,XSX\",\"SMC\",\"0xE001\",0xFFFF,1,\"V12_SERIES\",\n\"XOP\",\"SMC\",\"0xE002\",0xFFFF,1,\"V5\",\n");
                Check(db.LookupXbox("XSX", "SMC", 0xE001) == "FATAL: V12_SERIES", "prefiere el modelo elegido");
                Check(db.LookupXbox("XSX", "SMC", 0xE002).Contains("otro modelo: Xbox One]"), "avisa si es de otro modelo");
                Check(db.LookupXbox("XSX", "CPU", 0xE001).StartsWith("Código sin"), "no mezcla tipos");
                Check(ErrorDb.ParseCsv("a,\"b,\"\"c\"\"\"\r\n")[0][1] == "b,\"c\"", "CSV con comillas");
                Check(Throws(() => db.LoadPs5("<html/>")) && Throws(() => db.LoadXbox("")), "rechaza bases invalidas");

                Check(Board.FromInfo("Model: Raspberry Pi RP2\r\nBoard-ID: RPI-RP2\r\n") == Board.All[0], "detecta Pico");
                Check(Board.FromInfo("Board-ID: RP2350\r\n") == Board.All[1], "detecta Pico 2");
                var u = new byte[512];
                BitConverter.GetBytes(0x0A324655u).CopyTo(u, 0); BitConverter.GetBytes(0x9E5D5157u).CopyTo(u, 4);
                BitConverter.GetBytes(0xE48BFF56u).CopyTo(u, 28); BitConverter.GetBytes(0x0AB16F30u).CopyTo(u, 508);
                Check(Uf2.Check(u, Board.All[0]) == null && Uf2.Check(u, Board.All[1]) != null && Uf2.Check(new byte[512], Board.All[0]) != null, "valida UF2 y placa");

                var pico = new FakePico();
                var fw = Recursos.Leer("main.py");
                new RawRepl(pico).Upload(new Dictionary<string, byte[]> { { "modo.txt", Encoding.ASCII.GetBytes("xbox") }, { "main.py", fw } }, s => { });
                Check(pico.Files["main.py"].SequenceEqual(fw) && pico.Files["modo.txt"].Length == 4 && pico.Rebooted, "sube main.py completo y reinicia");
                var one = new Dictionary<string, byte[]> { { "main.py", fw } };
                var bad = new FakePico { Corrupt = true };
                Check(Throws(() => new RawRepl(bad).Upload(one, s => { })) && bad.Files.Count == 0, "copia corrupta no reemplaza main.py");
                Check(Throws(() => new RawRepl(new FakePico { Version = "(1, 22, 0, '')" }).Upload(one, s => { })), "rechaza MicroPython viejo");
                Console.WriteLine("puertos Pico ahora: [" + string.Join(",", PicoPort.Find()) + "]  BOOTSEL: " + (BootDrive.Find() != null));

                if (args.Length > 0) { Icono(Path.Combine(args[0], "icono.ico")); Capturas(args[0], args.Length > 1 ? args[1] : null); } // parte 1 o 2: se pueden correr a la vez en carpetas distintas
                Console.WriteLine("app: OK");
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
        }
    }
}
