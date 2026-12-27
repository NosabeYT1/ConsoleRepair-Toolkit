// Medidas de referencia del puerto HDMI en modo diodo y pantalla que las muestra.
// No usa la Pico: se comparan a ojo con lo que lee un tester de insercion USB-C con adaptador HDMI.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ConsoleRepairToolkit
{
    class ConsolaHdmi
    {
        public string Nombre, Nota;
        public string[] Pines; // pines 1 a 19 del HDMI, en el orden del conector

        // Valores de https://gpadtester.com/guides/console-hdmi-diode-test, consultados el 26-12-2026.
        // Se escriben solo las 14 senales (1 3 4 6 7 9 10 12 13 14 15 16 18 19); los cinco GND dan 0.07 en todas.
        static ConsolaHdmi De(string nombre, string valores, string nota)
        {
            var v = new Queue<string>(valores.Split(' '));
            return new ConsolaHdmi { Nombre = nombre, Nota = nota, Pines = Enumerable.Range(1, 19).Select(p => PinHdmi.EsGnd(p) ? "0.07" : v.Dequeue()).ToArray() };
        }

        const string Normal = "Son valores de una sola consola de cada modelo: otro tester puede dar unas centésimas más o menos.";

        public static readonly ConsolaHdmi[] Todas =
        {
            De("PS5", "0.84 0.84 0.84 0.84 0.84 0.84 0.84 0.84 0.70 OL 0.69 0.69 0.56 0.70",
                "Pin 1: la fuente leyó OL en su PS5. Aquí se muestra 0.84 porque otras dos medidas publicadas dan lo mismo en los ocho pines de datos. Faltan medidas de la PS5 Slim."),
            De("PS5 Pro", "0.85 0.85 0.85 0.85 0.85 0.85 0.85 0.85 0.71 OL 0.70 0.70 0.64 0.70", Normal),
            De("Series X", "0.80 0.80 0.80 0.80 0.80 0.80 0.80 0.80 0.66 0.60 0.66 0.68 0.65 0.70",
                "El pin 14 no da OL en esta consola. Según Repair Wiki, sí sale OL si mides sin la placa superior conectada."),
            De("Series S", "0.81 0.81 0.81 0.81 0.81 0.81 0.81 0.81 0.68 0.65 0.67 0.69 0.67 0.71",
                "El pin 14 no da OL en esta consola. Con multímetro, el taller XiRepair publica 0.77 en los datos y de 0.62 a 0.73 en el resto."),
            De("PS4", "0.61 0.53 0.53 0.53 0.53 0.53 0.54 0.54 0.52 OL 0.64 0.64 0.66 0.64",
                "La fuente leyó 0.61 en el pin 1, distinto de los demás datos. Puede ser propio de esa consola: lo normal es que coincidan."),
            De("PS4 Slim", "0.53 0.53 0.53 0.53 0.53 0.53 0.54 0.54 0.52 OL 0.64 0.64 0.65 0.63", Normal),
            De("PS4 Pro", "0.53 0.53 0.53 0.53 0.53 0.53 0.54 0.54 0.52 OL 0.64 0.64 0.65 0.63", Normal),
            De("Xbox One", "0.69 0.69 0.69 0.69 0.69 0.69 0.68 0.69 0.67 OL 0.60 0.60 0.52 0.62", Normal),
            De("One S", "0.75 0.75 0.75 0.75 0.75 0.75 0.75 0.75 0.64 OL 0.65 0.65 0.42 0.70", Normal),
            De("One X", "0.66 0.68 0.68 0.66 0.77 0.76 0.66 0.65 0.64 0.57 0.66 0.69 0.64 0.70",
                "Aquí los datos varían de 0.65 a 0.77 en la propia fuente, así que úsalos solo como orientación. El pin 14 no da OL."),
            De("PS3", "0.54 0.54 0.55 0.54 0.54 0.54 0.55 0.55 OL OL 0.56 0.56 0.60 0.55", Normal),
        };
    }

    static class PinHdmi
    {
        public static readonly Color Datos = Color.FromRgb(0x62, 0xAE, 0xFF), Control = Color.FromRgb(0x63, 0xD8, 0xCE), Cinco = Color.FromRgb(0xF4, 0xC5, 0x6A), Gnd = Color.FromRgb(0x8D, 0xA3, 0xAA);
        static readonly string[] Cortos = { "D2+", "GND", "D2−", "D1+", "GND", "D1−", "D0+", "GND", "D0−", "CK+", "GND", "CK−", "CEC", "UTIL", "SCL", "SDA", "GND", "+5V", "HPD" };

        public static bool EsGnd(int pin) { return pin == 2 || pin == 5 || pin == 8 || pin == 11 || pin == 17; }
        public static bool EsDato(int pin) { return pin <= 12 && !EsGnd(pin); }
        public static string Corto(int pin) { return Cortos[pin - 1]; }
        public static Color De(int pin) { return pin == 0 || EsGnd(pin) ? Gnd : EsDato(pin) ? Datos : pin == 18 ? Cinco : Control; }

        // Numero que muestra el tester (01 a 24): pines 1-10 en 02-11 y pines 11-19 en 14-22.
        public static int EnTester(int pin) { return pin <= 10 ? pin + 1 : pin + 3; }
        // 0 = carcasa o GND del tester, -1 = sin cable.
        public static int DeTester(int n) { return n == 1 || n == 12 || n == 13 || n == 24 ? 0 : n == 23 ? -1 : n <= 11 ? n - 1 : n - 3; }

        public static string Funcion(int pin)
        {
            if (EsGnd(pin)) return pin == 17 ? "Masa de SCL, SDA y CEC." : "Masa de una línea de datos.";
            if (EsDato(pin)) return "Lleva la imagen y el sonido. Si falla puede no haber imagen, o verse con cortes, puntos o solo a baja resolución.";
            switch (pin)
            {
                case 13: return "Control entre la consola y la TV. Si falla suele haber imagen, pero no se encienden juntas.";
                case 14: return "Retorno de audio en algunos equipos. En muchas consolas no se usa.";
                case 15:
                case 16: return "Por aquí la consola pregunta a la TV qué resoluciones acepta. Si falla puede no haber imagen o salir una resolución equivocada.";
                case 18: return "Alimentación de 5 V que la consola manda a la TV. Si falla, la TV puede no detectar la consola.";
                default: return "Por aquí la TV avisa que está conectada. Si falla, la consola puede no enviar imagen.";
            }
        }
    }

    class VistaHdmi
    {
        readonly Window win;
        readonly Action<string> navegar;
        readonly Action alCerrar;
        ConsolaHdmi consola;
        int pin = 1;
        bool adaptador;
        readonly Dictionary<int, Button> filas = new Dictionary<int, Button>(); // por numero del tester

        static string T(string es) { return Idioma.T(es); }
        E El<E>(string n) where E : class { return (E)win.FindName(n); }
        Brush Pincel(string k) { return (Brush)win.FindResource(k); }
        static Brush Color1(int p) { return new SolidColorBrush(PinHdmi.De(p)); }

        public VistaHdmi(Window win, Action<string> navegar, Action alCerrar)
        {
            this.win = win; this.navegar = navegar; this.alCerrar = alCerrar;
            El<Button>("cerrarHdmi").Click += (s, e) => Cerrar();
            El<Button>("hdmiVista").Click += (s, e) => { adaptador = !adaptador; Pintar(); };
            El<Button>("hdmiFuente").Click += (s, e) => this.navegar("https://gpadtester.com/guides/console-hdmi-diode-test");
        }

        public bool Abierta { get { return El<DockPanel>("cajaHdmi").IsVisible; } }

        public void Abrir(string preferida)
        {
            var tabs = El<WrapPanel>("hdmiConsolas");
            tabs.Children.Clear();
            adaptador = false;
            var inicial = ConsolaHdmi.Todas.FirstOrDefault(x => x.Nombre == preferida) ?? consola ?? ConsolaHdmi.Todas[0];
            foreach (var c in ConsolaHdmi.Todas)
            {
                var cual = c;
                var r = new RadioButton { Content = c.Nombre, GroupName = "hdmi", Style = (Style)win.FindResource("Pestana") };
                r.Checked += (s, e) => { consola = cual; if (Abierta) Pintar(); };
                tabs.Children.Add(r);
                if (c == inicial) r.IsChecked = true;
            }
            Pintar();
            El<DockPanel>("cajaHdmi").Visibility = Visibility.Visible;
            El<Button>("cerrarHdmi").Focus();
        }

        public void Cerrar()
        {
            El<DockPanel>("cajaHdmi").Visibility = Visibility.Collapsed;
            alCerrar();
        }

        void Pintar()
        {
            El<Grid>("hdmiMedidas").Visibility = adaptador ? Visibility.Collapsed : Visibility.Visible;
            El<Grid>("hdmiAdaptador").Visibility = adaptador ? Visibility.Visible : Visibility.Collapsed;
            El<WrapPanel>("hdmiConsolas").Visibility = adaptador ? Visibility.Collapsed : Visibility.Visible;
            El<Button>("hdmiVista").Content = adaptador ? T("Ver las medidas") : T("Armar el adaptador");
            El<TextBlock>("hdmiGuia").Text = adaptador
                ? T("Une una clavija HDMI con una placa USB-C para medir todo el puerto de una vez.")
                : T("Compara lo que marque tu tester con estos valores.");
            El<TextBlock>("hdmiNota").Text = adaptador
                ? T("La numeración es la del tester MECHANIC y la de GPadTester. Otro tester puede numerar los contactos de otra forma.")
                : T(consola.Nota);
            if (adaptador) PintarAdaptador();
            else { PintarFilas(); PintarPin(); }
        }

        public void ElegirPin(int p)
        {
            pin = p;
            foreach (var f in filas) f.Value.Background = PinHdmi.DeTester(f.Key) == pin ? Pincel("Linea") : Brushes.Transparent;
            PintarPin();
        }

        // Mismo orden que la pantalla del tester: 01-12 a la izquierda y 13-24 a la derecha.
        void PintarFilas()
        {
            var g = El<Grid>("hdmiPantalla");
            g.Children.Clear(); g.RowDefinitions.Clear();
            filas.Clear();
            for (int i = 0; i < 12; i++) g.RowDefinitions.Add(new RowDefinition());
            for (int n = 1; n <= 24; n++)
            {
                int p = PinHdmi.DeTester(n);
                bool izquierda = n <= 12;
                string valor = p == 0 ? "GND" : p < 0 ? "OL" : consola.Pines[p - 1];
                string rotulo = p == 0 ? T("carcasa") : p < 0 ? T("sin cable") : p + "  " + PinHdmi.Corto(p);
                var numero = new Border { Background = Color1(Math.Max(p, 0)), CornerRadius = new CornerRadius(4), Width = 28, Margin = new Thickness(6, 0, 6, 0),
                    Child = new TextBlock { Text = n.ToString("00"), Foreground = Pincel("Tinta"), FontWeight = FontWeights.SemiBold, FontSize = 13, TextAlignment = TextAlignment.Center } };
                var medida = new TextBlock { Text = valor, FontFamily = (FontFamily)win.FindResource("Mono"), FontSize = 16, Width = 44, Foreground = p > 0 && !PinHdmi.EsGnd(p) ? Pincel("Texto") : Pincel("Tenue"),
                    TextAlignment = izquierda ? TextAlignment.Right : TextAlignment.Left };
                var nombre = new TextBlock { Text = rotulo, FontSize = 12.5, Width = 66, Foreground = Pincel("Tenue"), VerticalAlignment = VerticalAlignment.Center, TextAlignment = izquierda ? TextAlignment.Left : TextAlignment.Right };
                var fila = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                foreach (var x in izquierda ? new UIElement[] { nombre, medida, numero } : new UIElement[] { numero, medida, nombre }) fila.Children.Add(x);
                var b = new Button { Content = fila, Style = (Style)win.FindResource("Contacto"), Background = p == pin ? Pincel("Linea") : Brushes.Transparent, IsEnabled = p > 0 };
                AutomationProperties.SetName(b, n.ToString("00") + ", " + rotulo + ", " + valor);
                if (p > 0) b.Click += (s, e) => ElegirPin(p);
                Grid.SetRow(b, (n - 1) % 12); Grid.SetColumn(b, izquierda ? 0 : 2);
                g.Children.Add(b);
                filas[n] = b;
            }
        }

        // Puerto de la consola visto de frente, con el lado ancho arriba: el pin 1 queda a la derecha.
        void PintarPuerto()
        {
            var c = El<Canvas>("hdmiPuerto");
            c.Children.Clear();
            c.Children.Add(new Path { Data = Geometry.Parse("M10,8 L410,8 Q418,8 418,16 L418,74 Q418,80 413,84 L384,108 Q380,112 374,112 L46,112 Q40,112 36,108 L7,84 Q2,80 2,74 L2,16 Q2,8 10,8 Z"),
                Fill = Pincel("Lateral"), Stroke = Pincel("Linea"), StrokeThickness = 2 });
            for (int p = 1; p <= 19; p++)
            {
                int q = p;
                bool arriba = p % 2 == 1;
                double x = 392 - (p - 1) * 20.2, y = arriba ? 20 : 66;
                bool este = p == pin;
                var caja = new Border { Width = 26, Height = 34, CornerRadius = new CornerRadius(5), Background = Color1(p), Cursor = System.Windows.Input.Cursors.Hand,
                    BorderBrush = este ? Brushes.White : Brushes.Transparent, BorderThickness = new Thickness(3), Opacity = este ? 1 : 0.62,
                    Child = new TextBlock { Text = p.ToString(), Foreground = Pincel("Tinta"), FontSize = 12.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                caja.MouseLeftButtonUp += (s, e) => ElegirPin(q);
                Canvas.SetLeft(caja, x - 13); Canvas.SetTop(caja, y);
                c.Children.Add(caja);
            }
        }

        void PintarPin()
        {
            PintarPuerto();
            string v = consola.Pines[pin - 1];
            El<TextBlock>("hdmiPin").Text = "Pin " + pin + " · " + PinHdmi.Corto(pin);
            El<TextBlock>("hdmiPin").Foreground = Color1(pin);
            El<TextBlock>("hdmiValor").Text = T("Normal: ") + v + T("   ·   en el tester: ") + PinHdmi.EnTester(pin).ToString("00");
            El<TextBlock>("hdmiFuncion").Text = T(PinHdmi.Funcion(pin));
            var g = El<StackPanel>("hdmiCasos");
            g.Children.Clear();
            if (PinHdmi.EsGnd(pin))
                Caso(g, "OL", T("Este pin no llega a masa. Revisa que la clavija haga contacto, el pin del puerto y su soldadura."));
            else
            {
                Caso(g, "≈ 0", T("Corto a masa. Busca pines doblados, puentes de soldadura y protecciones o filtros en corto junto al puerto."));
                if (v == "OL") Caso(g, "OL", T("Es lo normal en este pin de esta consola."));
                else Caso(g, "OL", T("Línea cortada. Revisa el pin del puerto, su soldadura, la pista y el filtro."));
                Caso(g, "±", PinHdmi.EsDato(pin)
                    ? T("Los ocho pines de datos deben dar casi lo mismo. Si uno se aleja más de 0.05 de los demás, revisa los componentes de esa línea.")
                    : pin == 15 || pin == 16 ? T("SCL y SDA deben parecerse. Si uno se aleja más de 0.05 del otro, revisa los componentes de esa línea.")
                    : T("Si se aleja mucho del valor normal, revisa los componentes de esa línea y compara con otra consola igual."));
            }
        }

        void Caso(Panel p, string lectura, string texto)
        {
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
            d.Children.Add(new Border { Width = 48, Height = 24, CornerRadius = new CornerRadius(6), Background = Pincel("Panel2"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = lectura, FontFamily = (FontFamily)win.FindResource("Mono"), FontWeight = FontWeights.SemiBold, FontSize = 13.5, Foreground = Pincel("Aviso"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            d.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 18, VerticalAlignment = VerticalAlignment.Center });
            p.Children.Add(d);
        }

        // Cada cable queda horizontal: a la izquierda el borne del HDMI y a la derecha el numero del tester.
        void PintarAdaptador()
        {
            var c = El<Canvas>("hdmiCables");
            c.Children.Clear();
            Rotulo(c, T("Clavija HDMI"), 0, 0, 170, 13, Pincel("Tenue"), TextAlignment.Left);
            Rotulo(c, T("Número en el tester"), 250, 0, 170, 13, Pincel("Tenue"), TextAlignment.Right);
            for (int n = 1; n <= 24; n++)
            {
                int p = PinHdmi.DeTester(n);
                double y = 32 + (n - 1) * 16.4 + (n > 12 ? 10 : 0);
                Rotulo(c, p == 0 ? T("Carcasa (GND)") : p < 0 ? T("sin cable") : T("Borne ") + p + "  " + PinHdmi.Corto(p), 0, y - 9, 122, 13, p > 0 ? Pincel("Texto") : Pincel("Tenue"), TextAlignment.Left);
                if (p >= 0)
                {
                    c.Children.Add(new Line { X1 = 130, X2 = 378, Y1 = y, Y2 = y, Stroke = Color1(p), StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    foreach (var x in new[] { 130.0, 378.0 })
                    {
                        var o = new Ellipse { Width = 9, Height = 9, Fill = Color1(p) };
                        Canvas.SetLeft(o, x - 4.5); Canvas.SetTop(o, y - 4.5); c.Children.Add(o);
                    }
                }
                Rotulo(c, n.ToString("00"), 392, y - 9, 28, 13, p >= 0 ? Pincel("Texto") : Pincel("Tenue"), TextAlignment.Right);
            }
        }

        static void Rotulo(Canvas c, string t, double x, double y, double ancho, double tam, Brush b, TextAlignment a)
        {
            var r = new TextBlock { Text = t, Width = ancho, FontSize = tam, Foreground = b, TextAlignment = a };
            Canvas.SetLeft(r, x); Canvas.SetTop(r, y); c.Children.Add(r);
        }
    }
}
