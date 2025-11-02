using Avalonia;
using System;

namespace Chart_Energy
{
    /// <summary>
    /// Classe principale du programme.
    /// Point d’entrée de l’application Avalonia (équivalent du Main dans une application .NET classique).
    /// Elle configure et démarre le cycle de vie de l’application de bureau.
    /// </summary>
    class Program
    {
        // ===============================================================
        // MÉTHODE PRINCIPALE (Main)
        // ---------------------------------------------------------------
        // Cette méthode est le point d’entrée de l’application.
        // Elle initialise Avalonia et démarre l’application avec
        // une "ClassicDesktopLifetime", c’est-à-dire une fenêtre classique
        // avec gestion native du cycle de vie (ouverture/fermeture).
        // ===============================================================

        /// <summary>
        /// Point d’entrée de l’application.
        /// Initialise le framework Avalonia et démarre le programme.
        /// </summary>
        /// <param name="args">Arguments de ligne de commande (non utilisés ici).</param>
        [STAThread]
        public static void Main(string[] args)
            => BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);

        // ===============================================================
        // MÉTHODE DE CONSTRUCTION DE L’APPLICATION
        // ---------------------------------------------------------------
        // Configure le moteur Avalonia :
        //  - Charge la classe App (App.axaml + App.axaml.cs)
        //  - Détecte automatiquement la plateforme (Windows, Linux, macOS)
        //  - Configure la police par défaut (InterFont)
        //  - Active la journalisation de trace pour le débogage
        // ===============================================================

        /// <summary>
        /// Crée et configure le constructeur Avalonia de l’application.
        /// Cette méthode est également utilisée par le designer Avalonia
        /// pour prévisualiser les vues dans l’IDE.
        /// </summary>
        /// <returns>Un objet <see cref="AppBuilder"/> prêt à exécuter.</returns>
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()     // Charge la classe App (point de départ Avalonia)
                .UsePlatformDetect()           // Détecte la plateforme (Windows, macOS, Linux)
                .WithInterFont()               // Définit la police "Inter" comme police par défaut
                .LogToTrace();                 // Active les logs (utile pour le débogage)
    }
}
