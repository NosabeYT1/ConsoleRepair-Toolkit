// Busca versiones nuevas en GitHub, las comprueba y reemplaza el .exe. La ventana pide permiso antes de descargar.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ConsoleRepairToolkit
{
    class Novedad
    {
        public Version Version;
        public string Url, Huella;
    }

    static class Actualizador
    {
        public const string Pagina = "https://github.com/NosabeYT1/ConsoleRepair-Toolkit/releases";
        // La lista completa, porque /latest no incluye las betas. Va por el numero del repositorio, que no cambia si se renombra.
        public const string Lista = "https://api.github.com/repositories/1509564567/releases?per_page=20";
        const string Descarga = @"^https://github\.com/NosabeYT1/[A-Za-z0-9._-]+/releases/download/[^?#]+\.zip$";
        const int Maximo = 50 * 1024 * 1024;

        public static readonly Version Actual = Corta(Assembly.GetExecutingAssembly().GetName().Version);
        public static string Agente { get { return "ConsoleRepairToolkit/" + Texto(Actual); } }

        static Version Corta(Version v) { return new Version(v.Major, v.Minor, Math.Max(v.Build, 0)); }
        public static string Texto(Version v) { return v.Build > 0 ? v.ToString(3) : v.ToString(2); }

        public static async Task<byte[]> Bajar(string url)
        {
            using (var w = new WebClient())
            {
                w.Headers[HttpRequestHeader.UserAgent] = Agente;
                return await w.DownloadDataTaskAsync(url);
            }
        }

        // La version publicada mas alta, si es mayor que la actual y GitHub da su huella; si no, null.
        public static Novedad Elegir(string json, Version actual)
        {
            var datos = new JavaScriptSerializer { MaxJsonLength = Maximo }.DeserializeObject(json) as object[];
            if (datos == null) throw new InvalidDataException("GitHub");
            Novedad mejor = null;
            foreach (var r in datos.OfType<Dictionary<string, object>>())
            {
                var m = Regex.Match(Campo(r, "tag_name"), @"^v(\d{1,4})\.(\d{1,4})(?:\.(\d{1,4}))?(?:-beta)?$");
                if (!m.Success || Campo(r, "draft") != "False") continue;
                var v = new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
                if (v <= actual || (mejor != null && v <= mejor.Version) || !r.ContainsKey("assets")) continue;
                var lista = r["assets"] as object[] ?? new object[0];
                foreach (var a in lista.OfType<Dictionary<string, object>>())
                {
                    string url = Campo(a, "browser_download_url"), huella = Campo(a, "digest");
                    if (!Regex.IsMatch(url, Descarga) || !Regex.IsMatch(huella, "^sha256:[0-9a-f]{64}$")) continue;
                    mejor = new Novedad { Version = v, Url = url, Huella = huella.Substring(7) };
                    break;
                }
            }
            return mejor;
        }

        static string Campo(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o != null ? o.ToString() : ""; }

        // Comprueba el zip y devuelve el .exe que trae.
        public static byte[] Extraer(byte[] zip, Novedad n)
        {
            if (!string.Equals(Uf2.Sha(zip), n.Huella, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("La descarga no coincide con la huella publicada en GitHub. No se cambió nada.");
            using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
            {
                // El unico .exe del zip, se llame como se llame: asi un cambio de nombre no corta las actualizaciones.
                var exes = z.Entries.Where(x => x.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToList();
                var e = exes.Count == 1 ? exes[0] : null;
                if (e == null || e.Length > Maximo) throw new InvalidDataException("La descarga no trae el programa. No se cambió nada.");
                using (var s = e.Open())
                using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
            }
        }

        static string Anterior(string exe) { return exe + ".anterior"; }

        // Windows no deja borrar un .exe abierto, pero si cambiarle el nombre: el viejo queda como respaldo.
        public static void Instalar(byte[] programa, Novedad n, string exe)
        {
            string nueva = exe + ".nueva", vieja = Anterior(exe);
            try
            {
                File.WriteAllBytes(nueva, programa);
                AssemblyName a;
                try { a = AssemblyName.GetAssemblyName(nueva); }
                catch (BadImageFormatException) { a = null; }
                if (a == null || Corta(a.Version) != n.Version)
                    throw new InvalidDataException("La descarga no trae el programa. No se cambió nada.");
                if (File.Exists(vieja)) File.Delete(vieja);
                File.Move(exe, vieja);
                try { File.Move(nueva, exe); }
                catch (Exception) { File.Move(vieja, exe); throw; }
            }
            finally { if (File.Exists(nueva)) File.Delete(nueva); }
        }

        // Si la version nueva no llega a abrirse, vuelve la anterior.
        public static void Revertir(string exe)
        {
            if (!File.Exists(Anterior(exe))) return;
            if (File.Exists(exe)) File.Delete(exe);
            File.Move(Anterior(exe), exe);
        }

        // La version nueva ya abrio: se quita el respaldo cuando la anterior termina de cerrarse.
        public static async Task Limpiar(string exe)
        {
            for (int i = 0; i < 10 && File.Exists(Anterior(exe)); i++)
            {
                await Task.Delay(1000);
                try { File.Delete(Anterior(exe)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
