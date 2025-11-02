using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Chart_Energy.Models;
using CsvHelper;
using CsvHelper.Configuration;

namespace Chart_Energy.Services
{
    /// <summary>
    /// Service chargé de l’importation et de la lecture des fichiers CSV.
    /// 
    /// Ce service permet :
    ///  - de valider la présence du fichier et de ses colonnes nécessaires ;
    ///  - de lire ligne par ligne le contenu via la bibliothèque CsvHelper ;
    ///  - de convertir les données brutes en objets <see cref="LoadRecord"/>;
    ///  - de retourner un <see cref="ImportResult"/> contenant les données prêtes à l’emploi.
    /// 
    /// Il gère automatiquement les formats de dates et de nombres les plus courants,
    /// et ignore les lignes invalides ou incomplètes.
    /// </summary>
    public sealed class CsvDataLoader
    {
        // --------------------------------------------------------------------
        // SECTION 1 : Lecture et transformation du fichier CSV
        // --------------------------------------------------------------------

        /// <summary>
        /// Charge et lit un fichier CSV de manière asynchrone, puis renvoie le résultat d’importation.
        /// </summary>
        /// <param name="filePath">Chemin complet du fichier CSV à lire.</param>
        /// <returns>
        /// Un objet <see cref="ImportResult"/> contenant les enregistrements valides 
        /// ou les erreurs rencontrées.
        /// </returns>
        public async Task<ImportResult> LoadAsync(string filePath)
        {
            // Vérifie la validité du chemin
            if (string.IsNullOrWhiteSpace(filePath))
                return ImportResult.FromError("CSV", "File path is empty.");

            // Vérifie l’existence du fichier
            if (!File.Exists(filePath))
                return ImportResult.FromError("CSV", $"File not found: {filePath}");

            try
            {
                // ----------------------------------------------------------------
                // Étape 1 : Configuration du lecteur CSV
                // ----------------------------------------------------------------
                var config = new CsvConfiguration(CultureInfo.InvariantCulture)
                {
                    // Première ligne = en-têtes
                    HasHeaderRecord = true,                   
                    // Autorise , ; ou Tabulation
                    DetectDelimiter = true,                   
                    // Supprime les espaces inutiles
                    TrimOptions = TrimOptions.Trim,
                    // Ignore les données mal formées
                    BadDataFound = null,
                    // Ignore les champs manquants
                    MissingFieldFound = null,
                    PrepareHeaderForMatch = args => args.Header?.Trim() ?? string.Empty
                };

                // ----------------------------------------------------------------
                // Étape 2 : Ouverture du fichier et préparation du lecteur CSV
                // ----------------------------------------------------------------
                using var stream = File.OpenRead(filePath);
                using var reader = new StreamReader(stream);
                using var csv = new CsvReader(reader, config);

                // Lecture de la ligne d’en-tête
                if (!await csv.ReadAsync() || !csv.ReadHeader())
                    return ImportResult.FromError(Path.GetFileName(filePath), "CSV header row is missing.");

                var header = csv.HeaderRecord ?? Array.Empty<string>();

                // Recherche dynamique des colonnes importantes
                var tsCol = Find(header, "Timestamp", "Time", "Date", "DateTime", "Datetime");
                var valCol = Find(header, "Value", "Load", "Amount");

                // Si les colonnes nécessaires sont introuvables, erreur
                if (tsCol is null || valCol is null)
                    return ImportResult.FromError(Path.GetFileName(filePath),
                        "Required columns not found. Expecting 'Timestamp' and 'Value' (case-insensitive).");

                // ----------------------------------------------------------------
                // Étape 3 : Lecture des données ligne par ligne
                // ----------------------------------------------------------------
                var records = new List<LoadRecord>(capacity: 4096);

                while (await csv.ReadAsync())
                {
                    // Récupère les champs de la ligne courante
                    var tsRaw = csv.GetField(tsCol);
                    var valRaw = csv.GetField(valCol);

                    // Convertit le timestamp et la valeur numérique
                    if (!TryParseDateTimeUtc(tsRaw, out var ts))
                        continue; // Ignore si la date est invalide

                    if (!TryParseDouble(valRaw, out var value))
                        continue; // Ignore si la valeur est invalide

                    // Ajoute l’enregistrement valide à la liste
                    records.Add(new LoadRecord(ts, value));
                }

                // ----------------------------------------------------------------
                // Étape 4 : Vérification et finalisation
                // ----------------------------------------------------------------
                if (records.Count == 0)
                    return ImportResult.FromError(Path.GetFileName(filePath), "No valid data rows were found.");

                // Trie les enregistrements par date pour cohérence
                records.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));

                // Retourne le résultat réussi
                return new ImportResult(records, Path.GetFileName(filePath));
            }
            catch (OperationCanceledException)
            {
                // Exception spéciale pour interruption : on la relaie telle quelle
                throw;
            }
            catch (Exception ex)
            {
                // Capture toute autre erreur inattendue
                return ImportResult.FromError(Path.GetFileName(filePath), $"CSV import failed: {ex.Message}");
            }
        }

        // --------------------------------------------------------------------
        // SECTION 2 : Méthodes utilitaires pour la lecture et la validation
        // --------------------------------------------------------------------

        /// <summary>
        /// Recherche dans les en-têtes du CSV la première colonne correspondant 
        /// à l’un des noms candidats spécifiés (insensible à la casse).
        /// </summary>
        /// <param name="header">Tableau d’en-têtes du fichier CSV.</param>
        /// <param name="candidates">Liste des noms possibles (ex. "Timestamp", "Date").</param>
        /// <returns>
        /// Le nom exact de la colonne trouvée, ou <c>null</c> si aucune correspondance.
        /// </returns>
        private static string? Find(string[] header, params string[] candidates)
        {
            foreach (var h in header)
            {
                foreach (var c in candidates)
                {
                    if (string.Equals(h, c, StringComparison.OrdinalIgnoreCase))
                        return h;
                }
            }
            return null;
        }

        /// <summary>
        /// Tente de convertir une chaîne en <see cref="DateTime"/> UTC.
        /// Accepte différents formats de date/heure courants, avec ou sans fuseau horaire.
        /// </summary>
        /// <param name="input">Chaîne représentant la date/heure à convertir.</param>
        /// <param name="utc">Résultat converti en heure UTC.</param>
        /// <returns>
        /// <c>true</c> si la conversion est réussie ; sinon <c>false</c>.
        /// </returns>
        private static bool TryParseDateTimeUtc(string? input, out DateTime utc)
        {
            utc = default;
            if (string.IsNullOrWhiteSpace(input))
                return false;

            // Liste de formats communs pris en charge
            string[] formats =
            {
                "yyyy-MM-dd HH:mm:ss",
                "yyyy-MM-ddTHH:mm:ss",
                "yyyy-MM-ddTHH:mm:ssZ",
                "yyyy/MM/dd HH:mm",
                "MM/dd/yyyy HH:mm",
                "dd/MM/yyyy HH:mm",
                "yyyy-MM-dd",
                "MM/dd/yyyy",
                "dd/MM/yyyy"
            };

            // Tentative avec formats spécifiques
            if (DateTime.TryParseExact(input.Trim(), formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dt))
            {
                utc = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                return true;
            }

            // Tentative générique de parsing
            if (DateTime.TryParse(input.Trim(), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dt))
            {
                utc = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                return true;
            }

            // Si toutes les tentatives échouent
            return false;
        }

        /// <summary>
        /// Tente de convertir une chaîne en nombre à virgule flottante (double).
        /// Utilise la culture invariante pour supporter les points décimaux (format anglais).
        /// </summary>
        /// <param name="input">Chaîne contenant la valeur à convertir.</param>
        /// <param name="value">Résultat converti si succès.</param>
        /// <returns>
        /// <c>true</c> si la conversion est réussie ; sinon <c>false</c>.
        /// </returns>
        private static bool TryParseDouble(string? input, out double value)
        {
            return double.TryParse(input?.Trim(),
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture, out value);
        }
    }
}
