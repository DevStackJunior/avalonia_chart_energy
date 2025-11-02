using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Xml.Linq;
using Chart_Energy.Models;

namespace Chart_Energy.Services
{
    /// <summary>
    /// Service responsable de la communication avec l’API ENTSO-E Transparency Platform.
    /// ---------------------------------------------------------------
    /// Rôle :
    ///   - Interroger l’API européenne pour obtenir les données de charge électrique.
    ///   - Gérer la conversion horaire (zones locales ↔ UTC).
    ///   - Transformer les données XML en objets <see cref="LoadRecord"/>.
    /// Utilisation :
    ///   Ce service est utilisé par le ViewModel LiveViewModel pour afficher
    ///   la consommation d’énergie suisse en temps réel (par heure).
    /// </summary>
    public sealed class ApiService
    {
        // ===============================================================
        // === CHAMPS PRIVÉS ET CONSTANTES ===============================
        // ===============================================================

        /// <summary>
        /// Client HTTP réutilisable pour exécuter les requêtes REST.
        /// </summary>
        private readonly HttpClient _httpClient = new();

        /// <summary>
        /// Générateur de nombres aléatoires (utile pour créer des données factices).
        /// </summary>
        private readonly Random _rng = new Random();

        /// <summary>
        /// Jeton de sécurité personnel utilisé pour accéder à l’API ENTSO-E.
        /// ⚠️ Ce token est nécessaire pour toute requête authentifiée.
        /// </summary>
        public const string _securityToken = "ae0e0365-eb95-4cda-b290-ad04d43faf11";

        // ===============================================================
        // === MÉTHODES PUBLIQUES =======================================
        // ===============================================================

        /// <summary>
        /// Construit une fenêtre de temps UTC correspondant à une journée locale complète.
        /// Exemple : pour "Europe/Zurich", gère automatiquement les jours de 23h ou 25h
        /// lors des changements d’heure (été/hiver).
        /// </summary>
        /// <param name="todayLocalDate">Date locale ciblée (ex. : 2025-11-02).</param>
        /// <param name="timeZoneId">Identifiant du fuseau horaire (ex. : "Europe/Zurich").</param>
        /// <returns>Tuple (fromUtc, toUtc) représentant le début et la fin de cette journée locale en UTC.</returns>
        public static (DateTime fromUtc, DateTime toUtc) BuildEntsoeWindowForLocalDay(DateTime todayLocalDate, string timeZoneId)
        {
            // Récupère les informations du fuseau horaire.
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

            // Création du début et de la fin de la journée locale.
            var localStart = new DateTime(todayLocalDate.Year, todayLocalDate.Month, todayLocalDate.Day, 0, 0, 0, DateTimeKind.Unspecified);
            var localEnd = localStart.AddDays(1);

            // Conversion en temps UTC selon les règles du fuseau (y compris le passage à l’heure d’été).
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, tz);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(localEnd, tz);

            return (fromUtc, toUtc);
        }

        /// <summary>
        /// Récupère la consommation électrique journalière (en MWh) depuis l’API ENTSO-E.
        /// Étapes :
        ///   1. Convertit la date UTC en date locale suisse.
        ///   2. Construit la fenêtre temporelle UTC correspondante.
        ///   3. Envoie une requête à l’API ENTSO-E.
        ///   4. Analyse le XML de réponse pour extraire les valeurs horaires.
        /// </summary>
        /// <param name="dateUtc">Date cible en UTC.</param>
        /// <returns>Liste ordonnée d’objets <see cref="LoadRecord"/> représentant la charge horaire.</returns>
        public async Task<IReadOnlyList<LoadRecord>> GetDailyLoadAsync(DateTime dateUtc)
        {
            // Définition du fuseau horaire suisse.
            var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

            // Conversion de la date UTC en date locale.
            var localDay = TimeZoneInfo.ConvertTimeFromUtc(dateUtc, tz).Date;

            // Construction de la fenêtre temporelle UTC correspondant à cette journée locale.
            var (fromUtc, toUtc) = BuildEntsoeWindowForLocalDay(localDay, "Europe/Zurich");

            // Formatage des bornes temporelles pour l’API ENTSO-E (format : yyyyMMddHHmm).
            string start = fromUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            string end = toUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);

            // Construction de l’URL d’appel API.
            // documentType=A65 → Load data ; processType=A16 → Realized load.
            var url = "https://web-api.tp.entsoe.eu/api"
                    + $"?securityToken={_securityToken}&documentType=A65&processType=A16"
                    + "&outBiddingZone_Domain=10YCH-SWISSGRIDZ"
                    + $"&periodStart={start}&periodEnd={end}";

            // Création et envoi de la requête HTTP GET.
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using var res = await _httpClient.SendAsync(req);
            res.EnsureSuccessStatusCode(); // Génère une exception si le code HTTP ≠ 200.

            // Lecture du contenu XML de la réponse.
            var xml = await res.Content.ReadAsStringAsync();

            // Analyse du XML via LINQ-to-XML pour en extraire les données.
            var xdoc = XDocument.Parse(xml);
            XNamespace ns = "urn:iec62325.351:tc57wg16:451-6:generationloaddocument:3:0";

            // Liste temporaire pour stocker les valeurs brutes (timestamp UTC, valeur).
            var raw = new List<(DateTime tsUtc, double val)>();

            // Chaque <Period> contient une série de mesures (par quart d’heure ou heure).
            foreach (var period in xdoc.Descendants(ns + "Period"))
            {
                var interval = period.Element(ns + "timeInterval");
                var startStr = interval?.Element(ns + "start")?.Value;
                var resStr = period.Element(ns + "resolution")?.Value;

                if (string.IsNullOrWhiteSpace(startStr) || string.IsNullOrWhiteSpace(resStr))
                    continue;

                // Conversion du début de période et de la résolution (PT60M = 1h, PT15M = 15min, etc.).
                if (!DateTime.TryParse(startStr, null, DateTimeStyles.AdjustToUniversal, out var periodStartUtc)) continue;
                if (!TryParseIsoDuration(resStr, out var step)) continue;

                // Lecture des points de mesure à l’intérieur de la période.
                foreach (var p in period.Elements(ns + "Point"))
                {
                    if (!int.TryParse(p.Element(ns + "position")?.Value, out int pos)) continue;
                    if (!double.TryParse(p.Element(ns + "quantity")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double val)) continue;

                    // Calcul du timestamp réel : début + (position - 1) * durée.
                    var ts = periodStartUtc.AddTicks(step.Ticks * (pos - 1));
                    raw.Add((ts, val));
                }
            }

            // Filtrage : ne garder que les points appartenant à la fenêtre du jour local.
            var inWindow = raw
                .Where(r => r.tsUtc >= fromUtc && r.tsUtc < toUtc)
                .OrderBy(r => r.tsUtc)
                .ToList();

            // Option : exclusion des données futures (si l’appel a lieu en cours de journée).
            var nowUtc = DateTime.UtcNow;
            inWindow = inWindow.Where(r => r.tsUtc <= nowUtc).ToList();

            // Agrégation horaire : regroupe les points en heures locales et calcule une moyenne.
            var hourly = inWindow
                .GroupBy(r => FloorToLocalHourAsUtc(r.tsUtc, tz))
                .Select(g => new LoadRecord(g.Key, g.Average(x => x.val)))
                .OrderBy(r => r.Timestamp)
                .ToList();

            return hourly;
        }

        // ===============================================================
        // === MÉTHODES PRIVÉES =========================================
        // ===============================================================

        /// <summary>
        /// Arrondit un timestamp UTC à l’heure locale inférieure la plus proche,
        /// puis reconvertit en UTC (utile pour grouper les données par heure).
        /// </summary>
        private static DateTime FloorToLocalHourAsUtc(DateTime tsUtc, TimeZoneInfo tz)
        {
            // Conversion UTC → heure locale.
            var local = TimeZoneInfo.ConvertTimeFromUtc(tsUtc, tz);

            // Troncature à l’heure entière.
            var flooredLocal = new DateTime(local.Year, local.Month, local.Day, local.Hour, 0, 0, DateTimeKind.Unspecified);

            // Retour en UTC pour assurer la cohérence des séries temporelles.
            return TimeZoneInfo.ConvertTimeToUtc(flooredLocal, tz);
        }

        /// <summary>
        /// Convertit une durée ISO-8601 (PT15M, PT30M, PT1H) en objet <see cref="TimeSpan"/>.
        /// Gère les formats standards utilisés dans les flux ENTSO-E.
        /// </summary>
        private static bool TryParseIsoDuration(string iso, out TimeSpan span)
        {
            span = default;

            // Formats typiques gérés par ENTSO-E.
            if (iso.Equals("PT1H", StringComparison.OrdinalIgnoreCase) || iso.Equals("PT60M", StringComparison.OrdinalIgnoreCase))
            {
                span = TimeSpan.FromHours(1);
                return true;
            }
            if (iso.Equals("PT30M", StringComparison.OrdinalIgnoreCase))
            {
                span = TimeSpan.FromMinutes(30);
                return true;
            }
            if (iso.Equals("PT15M", StringComparison.OrdinalIgnoreCase))
            {
                span = TimeSpan.FromMinutes(15);
                return true;
            }

            // Format générique : PT{n}M → n minutes.
            if (iso.StartsWith("PT", StringComparison.OrdinalIgnoreCase) && iso.EndsWith("M", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(iso.Substring(2, iso.Length - 3), out var m))
            {
                span = TimeSpan.FromMinutes(m);
                return true;
            }

            // Format inconnu.
            return false;
        }
    }
}
