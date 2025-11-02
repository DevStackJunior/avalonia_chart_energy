using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Chart_Energy.Models;
using ClosedXML.Excel;

namespace Chart_Energy.Services
{
    /// <summary>
    /// Service permettant de charger un fichier Excel (.xlsx) contenant des données
    /// de consommation énergétique et de le convertir en liste d’objets LoadRecord.
    /// </summary>
    public sealed class ExcelDataLoader
    {
        /// <summary>
        /// Charge le fichier Excel spécifié de manière asynchrone et renvoie les données extraites.
        /// </summary>
        /// <param name="filePath">Chemin complet du fichier Excel à charger.</param>
        /// <returns>Un objet ImportResult contenant les enregistrements extraits ou un message d'erreur.</returns>
        public Task<ImportResult> LoadAsync(string filePath)
        {
            // Vérifie si le chemin de fichier est vide ou invalide.
            if (string.IsNullOrWhiteSpace(filePath))
                return Task.FromResult(ImportResult.FromError("XLSX", "File path is empty."));

            // Vérifie que le fichier existe physiquement.
            if (!File.Exists(filePath))
                return Task.FromResult(ImportResult.FromError("XLSX", $"File not found: {filePath}"));

            try
            {
                // Ouvre le fichier Excel à l’aide de ClosedXML.
                using var wb = new XLWorkbook(filePath);

                // Sélectionne la première feuille du classeur.
                var ws = wb.Worksheet(1);

                // Crée un nom de source à partir du nom du fichier et de la feuille.
                var sourceName = $"{Path.GetFileName(filePath)}::{ws.Name}";

                // Récupère la première ligne, supposée contenir les en-têtes de colonnes.
                var headerRow = ws.Row(1);

                // Si la ligne d’en-tête est vide, on signale une erreur.
                if (headerRow.IsEmpty())
                    return Task.FromResult(ImportResult.FromError(sourceName, "Worksheet header row is empty."));

                // Crée un dictionnaire pour stocker les noms de colonnes et leur index.
                var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                // Trouve la dernière cellule utilisée dans la ligne d’en-tête.
                var lastCell = headerRow.LastCellUsed();

                // Si aucune cellule n’a été trouvée, on considère que la feuille est vide.
                if (lastCell == null)
                    return Task.FromResult(ImportResult.FromError(sourceName, "Worksheet header row not found."));

                // Parcourt les cellules de la première ligne pour construire le dictionnaire des en-têtes.
                for (int c = 1; c <= lastCell.Address.ColumnNumber; c++)
                {
                    var text = headerRow.Cell(c).GetString().Trim();

                    // Enregistre les en-têtes non vides dans le dictionnaire.
                    if (!string.IsNullOrEmpty(text))
                        headerMap[text] = c;
                }

                // Recherche des colonnes correspondant à la date et à la valeur.
                var tsCol = Find(headerMap, "Timestamp", "Time", "Date", "DateTime", "Datetime");
                var valCol = Find(headerMap, "Value", "Load", "Amount");

                // Si une des colonnes n’a pas été trouvée, renvoie une erreur descriptive.
                if (tsCol is null || valCol is null)
                    return Task.FromResult(ImportResult.FromError(sourceName,
                        "Required columns not found. Expecting 'Timestamp' and 'Value' (case-insensitive)."));

                // Initialise une liste pour stocker les enregistrements valides.
                var records = new List<LoadRecord>(capacity: 4096);

                // Définit la première ligne de données après les en-têtes.
                var firstDataRow = 2;

                // Trouve le numéro de la dernière ligne utilisée.
                var lastRowUsed = ws.LastRowUsed()?.RowNumber() ?? ws.RowCount();

                // Parcourt toutes les lignes de données.
                for (int r = firstDataRow; r <= lastRowUsed; r++)
                {
                    // Récupère les cellules correspondant au timestamp et à la valeur.
                    var tsCell = ws.Cell(r, tsCol.Value);
                    var valCell = ws.Cell(r, valCol.Value);

                    // Tente de convertir la cellule de date en DateTime UTC.
                    if (!TryGetDateTimeUtc(tsCell, out var ts))
                        continue; // Ignore la ligne si la date est invalide.

                    // Tente de convertir la cellule de valeur en double.
                    if (!TryGetDouble(valCell, out var value))
                        continue; // Ignore la ligne si la valeur est invalide.

                    // Ajoute un nouvel enregistrement valide à la liste.
                    records.Add(new LoadRecord(ts, value));
                }

                // Si aucun enregistrement n’a pu être lu, retourne une erreur.
                if (records.Count == 0)
                    return Task.FromResult(ImportResult.FromError(sourceName, "No valid data rows were found."));

                // Trie les enregistrements par ordre chronologique.
                records.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));

                // Retourne un résultat d’importation valide.
                return Task.FromResult(new ImportResult(records, sourceName));
            }
            catch (OperationCanceledException)
            {
                // Permet l’annulation du chargement si nécessaire.
                throw;
            }
            catch (Exception ex)
            {
                // Capture toute autre erreur (lecture, format, accès, etc.)
                return Task.FromResult(ImportResult.FromError(Path.GetFileName(filePath),
                    $"XLSX import failed: {ex.Message}"));
            }
        }

        /// <summary>
        /// Recherche la première correspondance entre une liste de noms possibles et les colonnes détectées.
        /// </summary>
        private static int? Find(Dictionary<string, int> headerMap, params string[] candidates)
        {
            // Parcourt tous les noms candidats donnés.
            foreach (var c in candidates)
            {
                // Si un nom correspond à une clé du dictionnaire, on retourne son index.
                if (headerMap.TryGetValue(c, out var col))
                    return col;
            }

            // Si aucun nom n’a été trouvé, retourne null.
            return null;
        }

        /// <summary>
        /// Tente de lire et de convertir une cellule Excel en valeur DateTime UTC.
        /// </summary>
        private static bool TryGetDateTimeUtc(IXLCell cell, out DateTime utc)
        {
            utc = default;

            // Si la cellule contient directement un type DateTime, on le convertit en UTC.
            if (cell.DataType == XLDataType.DateTime)
            {
                var dt = cell.GetDateTime();
                utc = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                return true;
            }

            // Si la cellule contient du texte, on tente de le parser.
            var text = cell.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(text))
                return false;

            // Formats possibles de date.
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

            // Tente une conversion stricte selon les formats connus.
            if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            {
                utc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
                return true;
            }

            // Tente une conversion plus flexible (tolère plus de variations de format).
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed))
            {
                utc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
                return true;
            }

            // Si aucune conversion n’a réussi, retourne false.
            return false;
        }

        /// <summary>
        /// Tente de convertir une cellule en nombre décimal (double).
        /// </summary>
        private static bool TryGetDouble(IXLCell cell, out double value)
        {
            // Si la cellule contient déjà un type numérique, on le récupère directement.
            if (cell.DataType == XLDataType.Number)
            {
                value = cell.GetDouble();
                return true;
            }

            // Sinon, on tente de lire la cellule comme texte et de la convertir.
            var text = cell.GetString()?.Trim();

            // Conversion textuelle en nombre (avec support des points décimaux).
            return double.TryParse(
                text,
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out value
            );
        }
    }
}
