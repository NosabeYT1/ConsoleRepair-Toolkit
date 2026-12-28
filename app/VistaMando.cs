// Pantalla del probador de mandos: sticks, circularidad, botones, gatillos y calibracion guiada.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ConsoleRepairToolkit
{
    // Dibujo de un stick: un sector por direccion, coloreado segun cuanto se aparta del circulo ideal.
    class Esfera
    {
        const double C = 108, R = 84;
        static readonly Color Corto = Color.FromRgb(0xF4, 0xB0, 0x4A), Justo = Color.FromRgb(0x4C, 0x9B, 0xFF), Largo = Color.FromRgb(0xB9, 0x7C, 0xFF);
        readonly Canvas capa = new Canvas();
        readonly Polygon[] sectores = new Polygon[Palanca.Sectores];
        readonly Polyline[] filo = new Polyline[Palanca.Sectores];
        double[] antes = new double[Palanca.Sectores];
        readonly Line brazo = new Line { X1 = C, Y1 = C, StrokeThickness = 1.5, Opacity = 0.8 };
        readonly Ellipse punto = new Ellipse { Width = 14, Height = 14, StrokeThickness = 3, Stroke = Brushes.White };
        readonly TextBlock error = new TextBlock { Width = 2 * C, TextAlignment = TextAlignment.Center, FontSize = 14, FontWeight = FontWeights.SemiBold, LineHeight = 20, Foreground = Brushes.White };
        public string Texto { get { return error.Text; } }

        // Guias de la calibracion: flecha y meta hacia donde hay que llevar el stick, y tramo del borde que falta.
        static readonly Brush Falta = new SolidColorBrush(Color.FromRgb(0xF4, 0xC5, 0x6A)), Hecho = new SolidColorBrush(Color.FromRgb(0x7C, 0xD1, 0x6E));
        readonly Line flecha = new Line { StrokeThickness = 5, StrokeEndLineCap = PenLineCap.Flat, Stroke = Falta };
        readonly Polygon punta = new Polygon { Fill = Falta };
        readonly Ellipse meta = new Ellipse { Width = 30, Height = 30, StrokeThickness = 4 };
        readonly Line[] borde = new Line[Palanca.Sectores];

        void AgregarGuias(Canvas c)
        {
            for (int i = 0; i < borde.Length; i++)
            {
                Point a = En(i - 0.38, 1.18), b = En(i + 0.38, 1.18);
                c.Children.Add(borde[i] = new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            }
            c.Children.Add(flecha); c.Children.Add(punta); c.Children.Add(meta);
            Guiar(-1, 0); Tramo(null);
        }

        static void Ver(UIElement e, bool v) { e.Visibility = v ? Visibility.Visible : Visibility.Hidden; }

        // Sector del dibujo (0 derecha, 12 abajo) de cada esquina: arriba izquierda, arriba derecha, abajo izquierda, abajo derecha.
        public static readonly int[] Esquinas = { 30, 42, 18, 6 };

        // etapa: 0 llevarlo a la esquina, 1 soltarlo, 2 listo.
        public void Guiar(int esquina, int etapa)
        {
            bool activa = esquina >= 0;
            capa.Opacity = activa ? 0.35 : 1;
            Ver(flecha, activa && etapa == 0); Ver(punta, activa && etapa == 0); Ver(meta, activa);
            if (!activa) return;
            int s0 = Esquinas[esquina];
            var m = etapa == 0 ? En(s0, 1) : new Point(C, C);
            meta.Stroke = etapa == 2 ? Hecho : Falta;
            Canvas.SetLeft(meta, m.X - 15); Canvas.SetTop(meta, m.Y - 15);
            Point a = En(s0, 0.2), b = En(s0, 0.56), p = En(s0, 0.76);
            flecha.X1 = a.X; flecha.Y1 = a.Y; flecha.X2 = b.X; flecha.Y2 = b.Y;
            var lado = new Vector(-(p.Y - b.Y), p.X - b.X) * 0.6;
            punta.Points = new PointCollection { p, b + lado, b - lado };
        }

        // Anillo exterior: amarillo lo que falta girar en esta vuelta, verde lo recorrido.
        public void Tramo(double[] radio)
        {
            for (int i = 0; i < borde.Length; i++) { Ver(borde[i], radio != null); if (radio != null) borde[i].Stroke = radio[i] > 0.7 ? Hecho : Falta; }
        }

        public Esfera(Canvas c, Brush linea, Brush texto, Brush fondo)
        {
            c.Children.Clear();
            c.Children.Add(Aro(fondo, linea));
            for (int i = 0; i < sectores.Length; i++) capa.Children.Add(sectores[i] = new Polygon { Opacity = 0.22 });
            for (int i = 0; i < filo.Length; i++) capa.Children.Add(filo[i] = new Polyline { StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(capa);
            c.Children.Add(Aro(null, linea));
            foreach (var x in new[] { new Line { X1 = 0, X2 = 2 * C, Y1 = C, Y2 = C }, new Line { X1 = C, X2 = C, Y1 = 0, Y2 = 2 * C } }) { x.Stroke = linea; c.Children.Add(x); }
            brazo.Stroke = texto; punto.Fill = new SolidColorBrush(Justo);
            Canvas.SetTop(error, C + 22);
            AgregarGuias(c);
            c.Children.Add(error); c.Children.Add(brazo); c.Children.Add(punto);
        }

        static Ellipse Aro(Brush fondo, Brush borde)
        {
            var e = new Ellipse { Width = 2 * R, Height = 2 * R, Stroke = borde, StrokeThickness = 1.5, Fill = fondo };
            Canvas.SetLeft(e, C - R); Canvas.SetTop(e, C - R);
            return e;
        }

        public static Color Tono(double radio)
        {
            // Hasta un 3 % se da por justo; quedarse corto cambia de color rapido, pasarse es normal y lo hace poco a poco.
            var hacia = radio < 1 ? Corto : Largo;
            double t = Math.Max(0, Math.Min(1, (Math.Abs(radio - 1) - 0.03) / (radio < 1 ? 0.03 : 0.12)));
            return Color.FromRgb((byte)(Justo.R + (hacia.R - Justo.R) * t), (byte)(Justo.G + (hacia.G - Justo.G) * t), (byte)(Justo.B + (hacia.B - Justo.B) * t));
        }

        static Point En(double sector, double radio) { double a = sector * 2 * Math.PI / Palanca.Sectores; return new Point(C + Math.Cos(a) * radio * R, C + Math.Sin(a) * radio * R); }

        public void Pintar(double x, double y, double[] radio, string texto)
        {
            if (!radio.SequenceEqual(antes))
            {
                antes = radio;
                int n = radio.Length;
                for (int i = 0; i < n; i++)
                {
                    // Cada tramo llega a la mitad del camino con sus vecinos: el borde queda continuo, sin dientes.
                    double r = radio[i], a = radio[(i + n - 1) % n], b = radio[(i + 1) % n];
                    Point p = En(i - 0.5, a > 0.2 ? (a + r) / 2 : r), q = En(i, r), s = En(i + 0.5, b > 0.2 ? (b + r) / 2 : r);
                    sectores[i].Points = new PointCollection { new Point(C, C), p, q, s };
                    sectores[i].Fill = filo[i].Stroke = new SolidColorBrush(Tono(r));
                    filo[i].Points = new PointCollection { p, q, s };
                    Ver(filo[i], r > 0.7); // el borde solo tiene sentido cerca del limite
                }
            }
            error.Text = texto;
            brazo.X2 = C + x * R; brazo.Y2 = C + y * R;
            Canvas.SetLeft(punto, brazo.X2 - 7); Canvas.SetTop(punto, brazo.Y2 - 7);
        }
    }

    class VistaMando
    {
        const int Vueltas = 4;
        static readonly CultureInfo Punto = CultureInfo.InvariantCulture;

        readonly Window win;
        readonly Func<string, string, string, bool, bool, Task<bool>> avisar; // titulo, texto, boton, preguntar, peligro
        readonly Action<string> navegar;
        readonly Action alCerrar;
        readonly DispatcherTimer cuadro = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        readonly DispatcherTimer rastreo = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        readonly Dictionary<Tecla, Border> chips = new Dictionary<Tecla, Border>();
        List<InfoMando> lista = new List<InfoMando>();
        readonly Dictionary<string, Dato> datos = new Dictionary<string, Dato>();
        Esfera izq, der;
        Mando mando;
        Calibrador calibrador;
        string id, fallido;
        bool buscando, ocupado, girando, pendiente, guardado;
        int vueltasI, vueltasD, esquina = -1, etapaI, etapaD;
        DateTime inicioGiro;
        TaskCompletionSource<bool> paso;
        Task guardando;

        public string ErrorIzq { get { return izq.Texto; } }
        public string ErrorDer { get { return der.Texto; } }
        public Func<List<InfoMando>> Buscar = Mandos.Buscar; // las pruebas ponen mandos simulados
        public int Pausa = 200;

        static string T(string es) { return Idioma.T(es); }
        E El<E>(string n) where E : class { return (E)win.FindName(n); }
        Brush Pincel(string k) { return (Brush)win.FindResource(k); }
        static void Ver(UIElement e, bool v) { e.Visibility = v ? Visibility.Visible : Visibility.Collapsed; }
        static string N(double v) { return v.ToString("0.00", Punto); }

        public VistaMando(Window win, Func<string, string, string, bool, bool, Task<bool>> avisar, Action<string> navegar, Action alCerrar)
        {
            this.win = win; this.avisar = avisar; this.navegar = navegar; this.alCerrar = alCerrar;
            cuadro.Tick += (s, e) => Pintar();
            rastreo.Tick += (s, e) => Rastrear();
            El<Button>("cerrarMando").Click += (s, e) => Cerrar();
            El<Button>("mandoReiniciar").Click += (s, e) => { if (mando != null) mando.Reiniciar(); };
            El<Button>("mandoGrande").Click += (s, e) => Vibrar(true, false);
            El<Button>("mandoPequeno").Click += (s, e) => Vibrar(false, true);
            El<Button>("mandoAmbos").Click += (s, e) => Vibrar(true, true);
            foreach (var n in new[] { "GI", "GD", "GA", "PI", "PD", "PA" })
            {
                bool g = n[0] == 'G', izq = n[1] != 'D', der = n[1] != 'I';
                El<Button>("lado" + n).Click += (s, e) => Pulsar(g, izq, der);
            }
            El<Button>("mandoCentro").Click += (s, e) => Calibrar(true);
            El<Button>("mandoRecorrido").Click += (s, e) => Calibrar(false);
            El<Button>("mandoDeshacer").Click += (s, e) => Deshacer();
            El<Button>("mandoGuardar").Click += (s, e) => Guardar();
            El<Button>("mandoXbox").Click += (s, e) => this.navegar("https://www.xbox.com/accessories-app");
            El<Button>("mandoSeguir").Click += (s, e) => Responder(true);
            El<Button>("mandoCancelar").Click += (s, e) => Responder(false);
        }

        public bool Abierta { get { return El<DockPanel>("cajaMando").IsVisible; } }
        public bool Ocupado { get { return ocupado; } }

        public void Abrir()
        {
            izq = new Esfera(El<Canvas>("mandoIzq"), Pincel("Linea"), Pincel("Texto"), Pincel("Lateral"));
            der = new Esfera(El<Canvas>("mandoDer"), Pincel("Linea"), Pincel("Texto"), Pincel("Lateral"));
            Ver(El<DockPanel>("cajaMando"), true);
            lista.Clear(); fallido = null;
            PintarLista();
            Elegir(null);
            cuadro.Start(); rastreo.Start();
            Rastrear();
            El<Button>("cerrarMando").Focus();
        }

        public async void Cerrar()
        {
            if (ocupado) return;
            if (pendiente && !await avisar(T("¿Cerrar sin guardar la calibración?"), T("Los cambios se pierden al apagar o reiniciar el mando."), T("Cerrar sin guardar"), true, true)) return;
            Terminar();
            Ver(El<DockPanel>("cajaMando"), false);
            alCerrar();
        }

        // Tambien al cerrar la app: si hay una calibracion a medias, se descarta.
        public void Terminar()
        {
            cuadro.Stop(); rastreo.Stop();
            if (guardando != null) ((IAsyncResult)guardando).AsyncWaitHandle.WaitOne(4000); // no cortar un guardado
            else if (ocupado && calibrador != null) Intentar(calibrador.Descartar);
            Soltar();
        }

        void Soltar()
        {
            if (mando != null) mando.Dispose();
            mando = null; calibrador = null; id = null; pendiente = guardado = false;
        }

        static bool Intentar(Action a)
        {
            try { a(); return true; }
            catch (IOException) { return false; }
            catch (ObjectDisposedException) { return false; }
        }

        // ------------------------------------------------------------ buscar y elegir
        async void Rastrear()
        {
            if (buscando) return;
            buscando = true;
            List<InfoMando> nueva = null;
            try { nueva = await Task.Run(Buscar); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            buscando = false;
            if (nueva == null || !Abierta || ocupado) return;
            if (mando != null && mando.Perdido) { Soltar(); lista.Clear(); }
            if (nueva.Select(x => x.Id).SequenceEqual(lista.Select(x => x.Id))) return;
            var cable = nueva.FirstOrDefault(x => x.Cable && !lista.Any(y => y.Id == x.Id));
            lista = nueva;
            if (id == null || !lista.Any(x => x.Id == id)) Elegir(lista.FirstOrDefault(x => x.Cable) ?? lista.FirstOrDefault());
            else if (cable != null && FaltaCable) Elegir(cable); // el aviso pidio el cable y ya lo conecto
            PintarLista();
        }

        void Elegir(InfoMando i)
        {
            Soltar();
            fallido = null;
            if (i != null)
            {
                id = i.Id;
                try { mando = i.Abrir(); }
                catch (IOException ex)
                {
                    fallido = ex.Message == "5" || ex.Message == "32"
                        ? T("Otro programa está usando el mando. Cierra Steam, DS4Windows o el que lo controle, y vuelve a conectarlo.")
                        : T("Windows no dejó abrir el mando. Desconéctalo, conéctalo otra vez y espera unos segundos.");
                }
            }
            ArmarBotones();
            Acomodar();
            Pintar();
        }

        void PintarLista()
        {
            var p = El<WrapPanel>("mandoLista");
            p.Children.Clear();
            for (int k = 0; k < lista.Count; k++)
            {
                var i = lista[k];
                int iguales = lista.Count(x => x.Nombre == i.Nombre), numero = lista.Take(k + 1).Count(x => x.Nombre == i.Nombre);
                var r = new RadioButton { Content = iguales > 1 ? i.Nombre + " (" + numero + ")" : i.Nombre, GroupName = "mandos", Style = (Style)win.FindResource("Pestana"), IsChecked = i.Id == id };
                r.Checked += (s, e) => { if (i.Id != id) Elegir(i); };
                p.Children.Add(r);
            }
        }

        const int Edge = 0x0DF2;
        bool FaltaCable { get { return mando != null && mando.Sony && !mando.Usb && mando.Pid != Edge; } }

        void Acomodar()
        {
            bool hay = mando != null, calibra = hay && mando.Canal != null;
            Ver(El<Grid>("mandoCuerpo"), hay);
            Ver(El<StackPanel>("mandoVacio"), !hay);
            El<TextBlock>("mandoVacioTexto").Text = fallido ?? T("Conecta un DualSense, DualShock 4 o mando de Xbox por USB. Por Bluetooth se pueden probar, pero no calibrar.");
            Ver(El<Border>("mandoPasos"), ocupado);
            Ver(El<Border>("mandoDatos"), !ocupado);
            foreach (var n in new[] { "mandoCentro", "mandoRecorrido" }) Ver(El<Button>(n), calibra || FaltaCable);
            Ver(El<Border>("mandoCable"), FaltaCable);
            Ver(El<TextBlock>("mandoNota"), !FaltaCable);
            Ver(El<Button>("mandoXbox"), hay && !mando.Sony);
            Ver(El<DockPanel>("mandoMotores"), hay && mando.PuedeVibrar && !mando.PorLado);
            Ver(El<Grid>("mandoLados"), hay && mando.PorLado);
            Ver(El<DockPanel>("mandoPie"), hay);
            foreach (var n in new[] { "mandoCentro", "mandoRecorrido", "mandoReiniciar", "cerrarMando" }) El<Button>(n).IsEnabled = !ocupado;
            if (FaltaCable) foreach (var n in new[] { "mandoCentro", "mandoRecorrido" }) El<Button>(n).IsEnabled = false;
            El<WrapPanel>("mandoLista").IsEnabled = !ocupado;
            Ver(El<Button>("mandoGuardar"), !ocupado && pendiente);
            Ver(El<Button>("mandoDeshacer"), !ocupado && calibrador != null && (pendiente || (guardado && calibrador.PuedeDeshacer)));
            if (!hay || FaltaCable) return;
            El<TextBlock>("mandoNota").Visibility = ocupado ? Visibility.Hidden : Visibility.Visible;
            El<TextBlock>("mandoNota").Foreground = Pincel(pendiente ? "Aviso" : "Tenue");
            El<TextBlock>("mandoNota").Text = pendiente ? T("Calibración sin guardar. Prueba los sticks: si quedaron bien, pulsa «Guardar en el mando»; si no, «Deshacer».")
                : !mando.Sony ? T("Para calibrar los sticks de Xbox se usa la app oficial Xbox Accessories. No todos los modelos lo permiten.")
                : !calibra ? T("En el DualSense Edge solo están las pruebas: guarda la calibración en los módulos de los sticks.")
                : T("De fábrica, los mandos de Sony suelen dar cerca de 10 % de error. Buscar 0 % no ayuda: en algunos juegos el stick se siente brusco.");
        }

        // ------------------------------------------------------------ dibujo
        static readonly Tecla[] Orden = { Tecla.Arriba, Tecla.Abajo, Tecla.Izquierda, Tecla.Derecha, Tecla.Sur, Tecla.Este, Tecla.Oeste, Tecla.Norte, Tecla.L1, Tecla.R1, Tecla.L2, Tecla.R2,
            Tecla.L3, Tecla.R3, Tecla.Menu1, Tecla.Menu2, Tecla.Inicio, Tecla.Tactil, Tecla.Mudo, Tecla.FnI, Tecla.FnD, Tecla.PalaI, Tecla.PalaD };
        static readonly string[] NombresSony = { "↑", "↓", "←", "→", "✕", "○", "□", "△", "L1", "R1", "L2", "R2", "L3", "R3", "Create", "Options", "PS", "Touchpad", "Mute", "Fn L", "Fn R", "LB", "RB" };
        static readonly string[] NombresXbox = { "↑", "↓", "←", "→", "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "LS", "RS", "View", "Menu" };

        void ArmarBotones()
        {
            var p = El<WrapPanel>("mandoBotones");
            p.Children.Clear(); chips.Clear();
            if (mando == null) return;
            foreach (var s in new[] { "Izq", "Der" })
                ArmarDatos("mando" + s + "Datos", s, "Error", T("Error de circularidad"), "Borde", T("Borde recorrido"), "Desvio", T("Desvío del centro"), "Maximo", T("Desvío máximo"),
                    "Ruido", T("Ruido en reposo"), "Sigma", T("Desviación σ"), "Alcance", T("Alcance mínimo"), "Radio", T("Radio mín. / máx."), "Zona", T("Zona muerta sugerida"), "Reposo", T("Reposo X / Y"));
            if (mando.Sony) ArmarDatos("mandoFicha", "", "Via", T("Tipo"), "Pid", T("Modelo"), "Hz", T("Lecturas por segundo"), "Pausa", T("Pausa máxima"), "Bateria", T("Batería"), "Bits", T("Resolución"));
            else ArmarDatos("mandoFicha", "", "Via", T("Tipo"), "Bits", T("Resolución"));
            for (int i = 0; i < Orden.Length; i++)
            {
                if ((mando.Tiene & Orden[i]) == 0) continue;
                string n = !mando.Sony ? NombresXbox[i] : Orden[i] == Tecla.Menu1 && !mando.DualSense ? "Share" : NombresSony[i];
                var b = new Border { MinWidth = 38, Height = 28, CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(0, 0, 5, 5), BorderThickness = new Thickness(1.5),
                    Child = new TextBlock { Text = n, FontSize = 12.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                chips[Orden[i]] = b;
                p.Children.Add(b);
            }
            El<TextBlock>("mandoL2").Text = mando.Sony ? "L2" : "LT"; El<TextBlock>("mandoR2").Text = mando.Sony ? "R2" : "RT";
        }

        public void Pintar()
        {
            if (mando == null) return;
            if (mando.Perdido)
            {
                if (ocupado) { Responder(false); return; }
                Elegir(null); lista.Clear(); PintarLista(); Rastrear();
                return;
            }
            mando.Leer((e, vistos, maxL, maxR) =>
            {
                if (girando) ContarVueltas();
                if (esquina >= 0) { Avanzar(ref etapaI, e.LX, e.LY); Avanzar(ref etapaD, e.RX, e.RY); }
                izq.Guiar(esquina, etapaI); der.Guiar(esquina, etapaD);
                izq.Tramo(girando ? mando.Izq.Radio : null); der.Tramo(girando ? mando.Der.Radio : null);
                izq.Pintar(e.LX, e.LY, mando.Izq.Radio, Leyenda(etapaI, vueltasI)); der.Pintar(e.RX, e.RY, mando.Der.Radio, Leyenda(etapaD, vueltasD));
                Textos("Izq", mando.Izq); Textos("Der", mando.Der); Ficha(e);
                foreach (var c in chips)
                {
                    bool ya = (e.Botones & c.Key) != 0, antes = (vistos & c.Key) != 0;
                    c.Value.Background = ya ? Pincel("Acento") : Pincel("Panel2");
                    c.Value.BorderBrush = ya ? Pincel("Acento") : antes ? Pincel("Bien") : Pincel("Panel2");
                    ((TextBlock)c.Value.Child).Foreground = ya ? Pincel("Tinta") : antes ? Pincel("Bien") : Pincel("Tenue");
                }
                int listos = chips.Keys.Count(k => (vistos & k) != 0);
                El<TextBlock>("mandoCuenta").Text = listos == chips.Count ? T("Todos los botones respondieron.") : T("Pulsa cada botón: ") + listos + " / " + chips.Count;
                El<TextBlock>("mandoCuenta").Foreground = Pincel(listos == chips.Count ? "Bien" : "Tenue");
                Gatillo("mandoL2", e.L2, maxL); Gatillo("mandoR2", e.R2, maxR);
            });
        }

        void Gatillo(string n, double v, double max)
        {
            El<Border>(n + "Barra").Width = El<Border>(n + "Fondo").ActualWidth * v;
            El<TextBlock>(n + "Valor").Text = P(v, "0");
            El<TextBlock>(n + "Max").Text = T("máx. ") + P(max, "0");
            El<TextBlock>(n + "Max").Foreground = Pincel(max > 0.98 ? "Bien" : "Tenue");
        }

        // 0 bien, 1 regular, 2 mal. Son orientativos: cada juego usa su propia zona muerta.
        public static int JuzgarCentro(double c) { return c <= 0.06 ? 0 : c <= 0.15 ? 1 : 2; }

        // Una medida: etiqueta pequena, valor grande y, si hace falta, una palabra que lo explica.
        class Dato { public TextBlock Valor, Nota; }

        void ArmarDatos(string grilla, string prefijo, params string[] pares) // clave, etiqueta, clave, etiqueta...
        {
            var g = El<Grid>(grilla);
            g.Children.Clear(); g.RowDefinitions.Clear(); g.ColumnDefinitions.Clear();
            for (int c = 0; c < 2; c++) g.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < pares.Length / 2; i++)
            {
                if (i % 2 == 0) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var d = new Dato
                {
                    Valor = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold },
                    Nota = new TextBlock { FontSize = 12, Margin = new Thickness(6, 0, 0, 2), VerticalAlignment = VerticalAlignment.Bottom }
                };
                var fila = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, -2, 0, 0) };
                fila.Children.Add(d.Valor); fila.Children.Add(d.Nota);
                var caja = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                caja.Children.Add(new TextBlock { Text = pares[i * 2 + 1], FontSize = 12, Foreground = Pincel("Tenue") });
                caja.Children.Add(fila);
                Grid.SetRow(caja, i / 2); Grid.SetColumn(caja, i % 2);
                g.Children.Add(caja);
                datos[prefijo + pares[i * 2]] = d;
            }
        }

        // nivel: -1 sin color, 0 bien, 1 regular, 2 mal. Un valor nulo se muestra como raya.
        void Poner(string clave, string valor, int nivel = -1, string nota = "")
        {
            var d = datos[clave];
            d.Valor.Text = valor ?? "—"; d.Nota.Text = valor == null ? "" : nota;
            d.Valor.Foreground = d.Nota.Foreground = Pincel(valor == null ? "Tenue" : nivel == 0 ? "Bien" : nivel == 1 ? "Aviso" : nivel == 2 ? "Peligro" : "Texto");
        }

        public string Medida(string clave) { return datos[clave].Valor.Text + " " + datos[clave].Nota.Text; }

        static string P(double v, string formato) { return (v * 100).ToString(formato, Punto) + " %"; }

        void Textos(string n, Palanca p)
        {
            El<TextBlock>("mando" + n + "Pos").Text = "X " + N(p.X) + " Y " + N(p.Y) + " R " + P(Math.Sqrt(p.X * p.X + p.Y * p.Y), "0");
            bool todo = p.Completo;
            Poner(n + "Error", todo ? p.Error.ToString("0.0", Punto) + " %" : null, p.Error > 13 ? 1 : 0);
            Poner(n + "Borde", P(p.Recorrido, "0"));
            int j = JuzgarCentro(p.Desvio), k = JuzgarCentro(p.Centro);
            Poner(n + "Desvio", p.Medido ? P(p.Desvio, "0.00") : null, j, j == 0 ? "" : j == 1 ? T("desviado") : T("deriva"));
            Poner(n + "Maximo", p.Medido ? P(p.Centro, "0.00") : null, k);
            Poner(n + "Ruido", p.Medido ? P(p.Ruido, "0.00") : null, p.Ruido > 0.08 ? 2 : p.Ruido > 0.04 ? 1 : 0);
            Poner(n + "Sigma", p.Medido ? P(p.Sigma, "0.00") : null);
            var lados = todo ? p.LadosCortos() : new List<int>();
            var borde = p.Radio;
            Poner(n + "Alcance", todo ? P(Math.Min(Math.Min(p.Izquierda, p.Derecha), Math.Min(p.Arriba, p.Abajo)), "0.0") : null, lados.Count > 0 ? 2 : 0, string.Concat(lados.Select(l => "→↓←↑"[l])));
            Poner(n + "Radio", todo ? N(borde.Where(r => r > 0.2).Min()) + " / " + N(borde.Max()) : null);
            Poner(n + "Zona", p.Medido ? p.ZonaMuerta + " %" : null);
            Poner(n + "Reposo", p.Medido ? N(p.ReposoX) + " / " + N(p.ReposoY) : null);
        }

        // Lo que dice el dibujo por dentro al calibrar: que hacer ahora.
        string Leyenda(int etapa, int vueltas)
        {
            if (girando) return vueltas >= Vueltas ? T("Listo") : Math.Min(vueltas + 1, Vueltas) + " / " + Vueltas;
            if (esquina >= 0) return etapa == 0 ? "" : etapa == 1 ? T("Suéltalo") : T("Listo");
            return "";
        }

        void Avanzar(ref int etapa, double x, double y)
        {
            double a = Esfera.Esquinas[esquina] * 2 * Math.PI / Palanca.Sectores;
            if (etapa == 0 && x * Math.Cos(a) + y * Math.Sin(a) > 0.8) etapa = 1;
            else if (etapa == 1 && Math.Sqrt(x * x + y * y) < 0.3) etapa = 2;
        }

        void Ficha(EstadoMando e)
        {
            Poner("Via", !mando.Sony ? "XInput" : mando.Usb ? "USB" : "Bluetooth");
            Poner("Bits", mando.Sony ? "8 bits" : "16 bits");
            if (!mando.Sony) return;
            Poner("Pid", "054C:" + mando.Pid.ToString("X4"));
            Poner("Hz", mando.PorSegundo > 0 ? mando.PorSegundo + " Hz" : null);
            Poner("Pausa", mando.PorSegundo > 0 ? mando.Pausa + " ms" : null);
            Poner("Bateria", e.Bateria == null ? null : e.Bateria + " %", e.Bateria < 20 ? 1 : 0);
        }

        async void Vibrar(bool grande, bool pequeno)
        {
            var m = mando;
            if (m == null) return;
            var fila = El<DockPanel>("mandoMotores");
            fila.IsEnabled = false; // uno a la vez, para no mezclarlos
            await Task.Run(() => m.Vibrar(grande, pequeno));
            await Task.Delay(1000);
            await Task.Run(() => m.Vibrar(false, false));
            fila.IsEnabled = true;
        }

        // DualSense: la vibracion y el lado se eligen por separado.
        async void Pulsar(bool grande, bool izquierdo, bool derecho)
        {
            var m = mando;
            if (m == null) return;
            var fila = El<Grid>("mandoLados");
            fila.IsEnabled = false;
            var r = await Task.Run(() => m.Pulsar(grande, izquierdo, derecho, 1000));
            fila.IsEnabled = true;
            if (m != mando || ocupado || !Abierta || r == Pulso.Bien || (r == Pulso.VolumenBajo && avisado == id)) return;
            if (r == Pulso.VolumenBajo) avisado = id;
            await avisar(r == Pulso.SinAudio ? T("No se pudo vibrar ese lado") : T("La vibración puede sentirse débil"),
                r == Pulso.SinAudio ? T("Esta vibración usa la salida de audio del mando. En el sonido de Windows, revisa que la salida «DualSense Wireless Controller» esté activada y con 4 canales, y que haya un solo DualSense por cable.")
                : T("Depende del volumen de Windows para la salida «DualSense Wireless Controller», y ahora está muy bajo o en silencio. Súbelo antes de dar por malo un lado."), T("Entendido"), false, false);
        }
        string avisado; // mando al que ya se le aviso del volumen

        // ------------------------------------------------------------ calibracion
        void Responder(bool si) { var p = paso; paso = null; if (p != null) p.TrySetResult(si); }

        void Informar(string titulo, string texto) { var t = Paso(titulo, texto, T("Seguir"), false); paso = null; }

        Task<bool> Paso(string titulo, string texto, string boton, bool activo)
        {
            El<TextBlock>("mandoPasoTitulo").Text = titulo;
            El<TextBlock>("mandoPasoTexto").Text = texto;
            El<Button>("mandoSeguir").Content = boton;
            El<Button>("mandoSeguir").IsEnabled = activo;
            paso = new TaskCompletionSource<bool>();
            return paso.Task;
        }

        void ContarVueltas()
        {
            if (mando.Izq.Completo) { vueltasI++; mando.Izq.ReiniciarGiro(); }
            if (mando.Der.Completo) { vueltasD++; mando.Der.ReiniciarGiro(); }
            int i = Math.Min(vueltasI, Vueltas), d = Math.Min(vueltasD, Vueltas);
            El<TextBlock>("mandoPasoTexto").Text = T("Gira los dos sticks despacio, tocando todo el borde y sin forzarlos.") + "\n\n" + T("Izquierdo: ") + i + " / " + Vueltas + "     " + T("Derecho: ") + d + " / " + Vueltas;
            // Un stick danado puede no completar las cuatro: con una y 20 segundos ya hay datos de todo el borde.
            El<Button>("mandoSeguir").IsEnabled = (i == Vueltas && d == Vueltas) || (i > 0 && d > 0 && (DateTime.UtcNow - inicioGiro).TotalSeconds > 20);
        }

        async void Calibrar(bool centro)
        {
            if (mando == null || mando.Canal == null || ocupado) return;
            if (!await avisar(centro ? T("Calibrar el centro") : T("Calibrar el recorrido"),
                (centro ? T("Corrige un stick que no vuelve al centro. No arregla uno gastado: si tiembla o salta, hay que cambiarlo.")
                        : T("Le enseña al mando hasta dónde llega cada stick. Úsalo al cambiar un stick o si no llega al borde."))
                + "\n\n" + T("El cambio es temporal hasta que lo guardes. No desconectes el cable y cierra los juegos y Steam."), T("Empezar"), true, false)) return;
            if (mando == null || ocupado) return;
            var m = mando;
            if (calibrador == null) calibrador = new Calibrador(m.Canal, m.DualSense) { Pausa = Pausa };
            var cal = calibrador;
            ocupado = true;
            Informar(T("Preparando el mando"), T("Espera unos segundos."));
            Acomodar();
            bool empezo = false, bien = false, cancelado = false;
            string fallo = null;
            try
            {
                await Task.Run((Action)cal.Preparar);
                empezo = true;
                if (centro) cancelado = !await PasosCentro(m, cal);
                else
                {
                    await Task.Run((Action)cal.RecorridoEmpezar);
                    m.Izq.ReiniciarGiro(); m.Der.ReiniciarGiro();
                    vueltasI = vueltasD = 0; inicioGiro = DateTime.UtcNow;
                    var t = Paso(T("Calibrar el recorrido"), "", T("Terminar"), false);
                    girando = true;
                    cancelado = !await t;
                    girando = false;
                    if (!cancelado) await Task.Run((Action)cal.RecorridoTerminar);
                }
                bien = !cancelado;
            }
            catch (CalibracionException ex) { fallo = T(ex.Message); }
            catch (IOException) { fallo = T("Se perdió la comunicación con el mando. No se guardó nada."); }
            catch (ObjectDisposedException) { fallo = T("Se perdió la comunicación con el mando. No se guardó nada."); }
            girando = false; paso = null; esquina = -1;
            if (bien) { pendiente = true; m.Reiniciar(); }
            else if (empezo)
            {
                // A medias: al reiniciarse, el mando vuelve a lo que tenia guardado.
                await Task.Run(() => { if (!m.Perdido) Intentar(cal.Descartar); });
                pendiente = false;
            }
            ocupado = false;
            Acomodar();
            if (fallo != null) await avisar(T("No se pudo calibrar"), fallo, T("Entendido"), false, false);
            else if (cancelado) await avisar(T("Calibración cancelada"), T("El mando se reinicia y conserva la calibración que tenía guardada. Si no aparece en unos segundos, desconéctalo y conéctalo otra vez."), T("Entendido"), false, false);
        }

        async Task<bool> PasosCentro(Mando m, Calibrador cal)
        {
            var hacia = new[] { T("arriba a la izquierda"), T("arriba a la derecha"), T("abajo a la izquierda"), T("abajo a la derecha") };
            await Task.Run((Action)cal.CentroEmpezar);
            for (int i = 0; i < 4; i++)
            {
                string titulo = T("Calibrar el centro") + "  ·  " + (i + 1) + " / 4", texto = T("Lleva los dos sticks hacia ") + hacia[i] + T(" y suéltalos. Cuando estén quietos, sin tocarlos, pulsa «Seguir».");
                esquina = i; etapaI = etapaD = 0;
                if (!await Paso(titulo, texto, T("Seguir"), true)) return false;
                bool sueltos = false, quietos = false;
                while (!sueltos || !quietos)
                {
                    // Se espera hasta segundo y medio a que dejen de moverse: una muestra en movimiento deja el centro mal.
                    for (int k = 0; k < 15; k++)
                    {
                        m.Leer((e, v, a, b) =>
                        {
                            sueltos = Math.Max(Math.Abs(e.LX) + Math.Abs(e.LY), Math.Abs(e.RX) + Math.Abs(e.RY)) < 0.6;
                            quietos = m.Izq.Quieto && m.Der.Quieto;
                        });
                        if (!sueltos || quietos || m.Perdido) break;
                        await Task.Delay(100);
                    }
                    if (sueltos && !quietos)
                    {
                        if (!await Paso(titulo, T("Los sticks todavía se mueven. No los toques y vuelve a pulsar «Seguir». Si sigue saliendo sin tocarlos, el stick está gastado."), T("Seguir"), true)) return false;
                        continue;
                    }
                    if (!sueltos && !await Paso(titulo, T("Suelta los dos sticks y vuelve a pulsar «Seguir»."), T("Seguir"), true)) return false;
                }
                esquina = -1;
                Informar(titulo, T("Midiendo. No toques los sticks."));
                await Task.Run((Action)cal.CentroMuestra);
                if (m.Perdido) return false;
            }
            await Task.Run((Action)cal.CentroTerminar);
            return true;
        }

        async void Deshacer()
        {
            if (calibrador == null || ocupado) return;
            var cal = calibrador; var m = mando;
            ocupado = true; Acomodar();
            Informar(T("Deshacer"), T("Espera unos segundos."));
            // El DualSense recibe sus valores de vuelta; el DualShock 4 se reinicia y descarta lo no guardado.
            bool ok = await Task.Run(() => Intentar(cal.PuedeDeshacer ? (Action)cal.Deshacer : cal.Descartar));
            ocupado = false; paso = null;
            if (ok) { pendiente = cal.PuedeDeshacer && guardado; m.Reiniciar(); }
            Acomodar();
            if (!ok) await avisar(T("No se pudo deshacer"), T("Desconecta el mando y vuelve a conectarlo: lo que no se guardó se pierde."), T("Entendido"), false, false);
        }

        async void Guardar()
        {
            if (calibrador == null || ocupado || !pendiente) return;
            if (!await avisar(T("¿Guardar la calibración en el mando?"), T("Reemplaza la que tiene guardada y queda para la consola y el PC. No desconectes el cable mientras se guarda."), T("Guardar en el mando"), true, true)) return;
            if (calibrador == null || ocupado) return;
            var cal = calibrador;
            string fallo = null;
            ocupado = true; Acomodar();
            Informar(T("Guardando"), T("No desconectes el cable."));
            try { guardando = Task.Run((Action)cal.Guardar); await guardando; }
            catch (CalibracionException ex) { fallo = T(ex.Message); }
            catch (IOException) { fallo = T("El mando no confirmó el guardado. Desconéctalo, vuelve a conectarlo y repite la prueba para ver cómo quedó."); }
            guardando = null; ocupado = false; paso = null;
            if (fallo == null) { pendiente = false; guardado = true; }
            Acomodar();
            await avisar(fallo == null ? T("Calibración guardada") : T("No se pudo guardar"), fallo ?? T("Repite la prueba para comprobar el centro y la circularidad."), T("Entendido"), false, false);
        }
    }
}
