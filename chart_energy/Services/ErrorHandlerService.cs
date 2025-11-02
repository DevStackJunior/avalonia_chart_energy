using System;

namespace Chart_Energy.Services
{
    /// <summary>
    /// Service responsable de la gestion et de la mise en forme des messages d’erreur.
    /// 
    /// Ce service centralise la façon dont les exceptions sont converties en texte lisible
    /// pour l’utilisateur ou le développeur. Il permet une présentation cohérente
    /// des erreurs à travers toute l’application.
    /// 
    /// Il peut être étendu ultérieurement pour :
    ///  - enregistrer les erreurs dans un fichier log ;
    ///  - envoyer les erreurs à un service distant ;
    ///  - afficher les erreurs dans une fenêtre utilisateur.
    /// </summary>
    public class ErrorHandlerService
    {
        // --------------------------------------------------------------------
        // SECTION 1 : Méthode publique de formatage d’erreur
        // --------------------------------------------------------------------

        /// <summary>
        /// Construit un message d’erreur complet et lisible à partir d’un texte personnalisé
        /// et d’une exception capturée.
        /// 
        /// Cette méthode combine le message d’erreur applicatif avec :
        ///  - le message spécifique de l’exception (<see cref="Exception.Message"/>)
        ///  - la trace d’exécution (<see cref="Exception.StackTrace"/>)
        /// 
        /// Le texte retourné est destiné à être affiché dans un message d’alerte,
        /// une console ou une zone de log.
        /// </summary>
        /// <param name="message">
        /// Message explicatif fourni par le code appelant.
        /// Sert de contexte à l’erreur (ex. : "Erreur lors de l’import du fichier CSV").
        /// </param>
        /// <param name="ex">
        /// Exception capturée qui contient les détails techniques de l’erreur.
        /// </param>
        /// <returns>
        /// Chaîne de caractères formatée contenant le message complet, incluant :
        ///  - le message contextuel,
        ///  - le message de l’exception,
        ///  - et la pile d’appels (Stack Trace).
        /// </returns>
        public string Printable(string message, Exception ex)
        {
            // ----------------------------------------------------------------
            // Étape 1 : Concatène le message utilisateur avec les détails techniques
            // ----------------------------------------------------------------
            // - "message" → contexte de l’erreur
            // - ex.Message → texte de l’exception (souvent la cause directe)
            // - ex.StackTrace → emplacement exact de l’erreur dans le code
            //
            // Utilisation du retour à la ligne \n pour la lisibilité dans les journaux
            // ----------------------------------------------------------------

            return $"{message}\nException Message: {ex.Message}\nStack Trace: {ex.StackTrace}";
        }
    }
}
