using System;
using System.Collections.Generic;
using System.Linq;
using Chart_Energy.Models;

namespace Chart_Energy.Services
{
    /// <summary>
    /// Service chargé de transformer, agréger et préparer les données 
    /// issues des fichiers importés (CSV ou Excel) avant leur affichage.
    /// 
    /// Il offre deux fonctionnalités principales :
    /// 1. Convertir une liste brute de <see cref="LoadRecord"/> en modèle graphique.
    /// 2. Agréger les données selon une échelle temporelle (jour, mois, année).
    /// </summary>
    public sealed class DataTransformationService
    {
        // --------------------------------------------------------------------
        // SECTION 1 : Définition de l’échelle d’agrégation
        // --------------------------------------------------------------------

        /// <summary>
        /// Énumération représentant les niveaux possibles de regroupement des données.
        /// </summary>
        public enum ImportScale
        {
            /// <summary>
            /// Données agrégées à l’heure (par jour).
            /// </summary>
            Day,

            /// <summary>
            /// Données agrégées par jour (dans le mois).
            /// </summary>
            Month,

            /// <summary>
            /// Données agrégées par mois (dans l’année).
            /// </summary>
            Year
        }

        // --------------------------------------------------------------------
        // SECTION 2 : Conversion simple en modèle graphique
        // --------------------------------------------------------------------

        /// <summary>
        /// Convertit une liste d’enregistrements de consommation (<see cref="LoadRecord"/>)
        /// en un modèle prêt à être utilisé dans un graphique (<see cref="ChartSeriesModel"/>).
        /// </summary>
        /// <param name="records">Liste des enregistrements à transformer.</param>
        /// <param name="title">Titre optionnel de la série (nom de la source, etc.).</param>
        /// <returns>
        /// Un objet <see cref="ChartSeriesModel"/> contenant les dates et valeurs extraites.
        /// Retourne une série vide si <paramref name="records"/> est nul ou vide.
        /// </returns>
        public ChartSeriesModel ToSeries(IReadOnlyList<LoadRecord> records, string? title = null)
        {
            // Vérifie si la collection d'entrée est vide ou inexistante
            if (records is null || records.Count == 0)
                return new ChartSeriesModel(Array.Empty<DateTime>(), Array.Empty<double>(), title);

            // Prépare des tableaux pour les temps et les valeurs
            var n = records.Count;
            var times = new DateTime[n];
            var values = new double[n];

            // Copie les données dans les tableaux correspondants
            for (int i = 0; i < n; i++)
            {
                times[i] = records[i].Timestamp;
                values[i] = records[i].Value;
            }

            // Crée et retourne un modèle de série complet
            return new ChartSeriesModel(times, values, title);
        }

        // --------------------------------------------------------------------
        // SECTION 3 : Agrégation des données selon une échelle temporelle
        // --------------------------------------------------------------------

        /// <summary>
        /// Agrège une collection de <see cref="LoadRecord"/> selon un niveau de regroupement
        /// temporel (par heure, par jour ou par mois) et calcule la moyenne des valeurs
        /// pour chaque groupe temporel.
        /// </summary>
        /// <param name="records">Enregistrements à agréger.</param>
        /// <param name="scale">Échelle de regroupement : jour, mois ou année.</param>
        /// <returns>
        /// Une séquence d’enregistrements agrégés contenant la date moyenne et la valeur moyenne.
        /// </returns>
        public IEnumerable<LoadRecord> Aggregate(IEnumerable<LoadRecord> records, ImportScale scale)
        {
            // Si aucun enregistrement n’est fourni, on sort immédiatement
            if (records is null)
                yield break;

            // ----------------------------------------------------------------
            // Étape 1 : Nettoyage et normalisation des données
            // ----------------------------------------------------------------
            var cleaned = records
                .Where(r => r is not null)                 // Élimine les enregistrements nuls
                .Select(MapToWorkingShape)                // Convertit les dates en UTC
                .Where(r => r.HasValue)                   // Supprime les valeurs invalides
                .Select(r => r!.Value)
                .Where(r => !double.IsNaN(r.Value) && !double.IsInfinity(r.Value)) // Supprime les NaN ou infinis
                .OrderBy(r => r.TimestampUtc);            // Trie chronologiquement

            // ----------------------------------------------------------------
            // Étape 2 : Choix du regroupement en fonction de l’échelle
            // ----------------------------------------------------------------
            Func<WorkingRecord, DateTime> bucketSelector = scale switch
            {
                ImportScale.Day => static r => TruncateToHourUtc(r.TimestampUtc),
                ImportScale.Month => static r => TruncateToDayUtc(r.TimestampUtc),
                ImportScale.Year => static r => TruncateToMonthUtc(r.TimestampUtc),
                _ => throw new NotSupportedException($"Scale {scale} not supported.")
            };

            // ----------------------------------------------------------------
            // Étape 3 : Groupement et calcul de la moyenne
            // ----------------------------------------------------------------
            var groups = cleaned.GroupBy(bucketSelector).OrderBy(g => g.Key);

            foreach (var g in groups)
            {
                // Moyenne des valeurs dans le groupe (ex : moyenne horaire)
                var avg = g.Average(x => x.Value);

                // Création d’un nouvel enregistrement agrégé
                yield return new LoadRecord(g.Key, avg);
            }
        }

        // --------------------------------------------------------------------
        // SECTION 4 : Méthodes internes utilitaires (helpers)
        // --------------------------------------------------------------------

        #region Helpers

        /// <summary>
        /// Structure interne utilisée pour manipuler des données UTC propres.
        /// Simplifie le regroupement et la gestion du fuseau horaire.
        /// </summary>
        private readonly record struct WorkingRecord(DateTime TimestampUtc, double Value);

        /// <summary>
        /// Convertit un <see cref="LoadRecord"/> en structure normalisée <see cref="WorkingRecord"/>,
        /// en s’assurant que la date est bien exprimée en UTC.
        /// </summary>
        private static WorkingRecord? MapToWorkingShape(LoadRecord r)
        {
            if (r is null)
                return null;

            DateTime ts = r.Timestamp;

            // Si la date n’a pas d’indication de fuseau horaire, on la considère comme UTC
            if (ts.Kind == DateTimeKind.Unspecified)
                ts = DateTime.SpecifyKind(ts, DateTimeKind.Utc);
            // Si la date est locale, on la convertit en UTC
            else if (ts.Kind == DateTimeKind.Local)
                ts = ts.ToUniversalTime();

            return new WorkingRecord(ts, r.Value);
        }

        /// <summary>
        /// Tronque une date UTC à l’heure la plus proche (minutes et secondes mises à zéro).
        /// Utilisé pour le regroupement "jour".
        /// </summary>
        private static DateTime TruncateToHourUtc(DateTime tsUtc)
        {
            return new DateTime(tsUtc.Year, tsUtc.Month, tsUtc.Day, tsUtc.Hour, 0, 0, 0, DateTimeKind.Utc);
        }

        /// <summary>
        /// Tronque une date UTC au jour (heures et minutes mises à zéro).
        /// Utilisé pour le regroupement "mois".
        /// </summary>
        private static DateTime TruncateToDayUtc(DateTime tsUtc)
        {
            return new DateTime(tsUtc.Year, tsUtc.Month, tsUtc.Day, 0, 0, 0, 0, DateTimeKind.Utc);
        }

        /// <summary>
        /// Tronque une date UTC au premier jour du mois (utilisé pour le regroupement annuel).
        /// </summary>
        private static DateTime TruncateToMonthUtc(DateTime tsUtc)
        {
            return new DateTime(tsUtc.Year, tsUtc.Month, 1, 0, 0, 0, 0, DateTimeKind.Utc);
        }

        #endregion
    }
}
