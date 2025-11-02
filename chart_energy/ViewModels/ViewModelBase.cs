using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Chart_Energy.ViewModels
{
    /// <summary>
    /// Classe de base abstraite pour tous les ViewModels de l’application.
    /// Elle implémente le mécanisme de notification de propriété (INotifyPropertyChanged),
    /// indispensable pour que l’interface utilisateur se mette automatiquement à jour
    /// lorsque des valeurs changent dans le modèle.
    /// 
    /// Toute classe héritant de ViewModelBase bénéficie ainsi :
    ///  - de la gestion centralisée de la notification de changement ;
    ///  - d’une méthode générique pour modifier des champs privés ;
    ///  - d’un code simplifié et cohérent dans toutes les sous-classes.
    /// </summary>
    public abstract class ViewModelBase : INotifyPropertyChanged
    {
        // --------------------------------------------------------------------
        // SECTION 1 : Notification de changement de propriété
        // --------------------------------------------------------------------

        /// <summary>
        /// Événement standard du pattern INotifyPropertyChanged.
        /// Il est déclenché chaque fois qu’une propriété du ViewModel change de valeur.
        /// 
        /// Cet événement est écouté automatiquement par le moteur de data binding
        /// (WPF, Avalonia, etc.), qui met alors à jour l’interface liée.
        /// </summary>
        public event PropertyChangedEventHandler? PropertyChanged;

        // --------------------------------------------------------------------
        // SECTION 2 : Méthode de notification (utilisée par les propriétés)
        // --------------------------------------------------------------------

        /// <summary>
        /// Déclenche l’événement <see cref="PropertyChanged"/> pour signaler
        /// à la vue qu’une propriété vient d’être modifiée.
        /// 
        /// L’attribut <see cref="CallerMemberName"/> permet de remplir automatiquement
        /// le nom de la propriété appelante, évitant ainsi les chaînes de caractères en dur.
        /// </summary>
        /// <param name="name">
        /// Nom de la propriété ayant changé.
        /// Ce paramètre est optionnel : il est automatiquement renseigné
        /// par le compilateur au moment de l’appel.
        /// </param>
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            // Si des abonnés écoutent l’événement, on le déclenche
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        // --------------------------------------------------------------------
        // SECTION 3 : Méthode utilitaire générique pour la mise à jour des propriétés
        // --------------------------------------------------------------------

        /// <summary>
        /// Permet de définir la valeur d’une propriété tout en gérant automatiquement
        /// la notification de changement à la vue.
        /// 
        /// Cette méthode est utilisée dans les ViewModels pour simplifier la syntaxe :
        /// 
        /// Exemple :
        /// <code>
        /// private string _title;
        /// public string Title
        /// {
        ///     get => _title;
        ///     set => SetProperty(ref _title, value);
        /// }
        /// </code>
        /// 
        /// Cela évite d’écrire manuellement :
        /// <code>
        /// if (_title != value)
        /// {
        ///     _title = value;
        ///     OnPropertyChanged();
        /// }
        /// </code>
        /// </summary>
        /// <typeparam name="T">
        /// Type de la propriété concernée (par exemple : string, int, double…).
        /// </typeparam>
        /// <param name="field">
        /// Référence au champ privé correspondant à la propriété.
        /// (passé par référence pour pouvoir modifier sa valeur réelle)
        /// </param>
        /// <param name="value">
        /// Nouvelle valeur à attribuer à la propriété.
        /// </param>
        /// <param name="name">
        /// Nom de la propriété (rempli automatiquement par le compilateur).
        /// </param>
        /// <returns>
        /// <c>true</c> si la valeur a été modifiée,
        /// <c>false</c> si la valeur était déjà identique (aucune notification envoyée).
        /// </returns>
        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            // Vérifie si la nouvelle valeur est identique à l’ancienne
            // → Si rien ne change, inutile d’actualiser la vue
            if (Equals(field, value))
                return false;

            // Met à jour la valeur réelle du champ
            field = value;

            // Informe la vue du changement pour mise à jour automatique
            OnPropertyChanged(name);

            // Retourne true pour indiquer qu’une modification a eu lieu
            return true;
        }
    }
}
