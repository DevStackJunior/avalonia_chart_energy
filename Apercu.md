# 📊 Dynamic Energy Load Chart - Avalonia C#

## 🧭 Description

Ce projet implémente une **application de visualisation graphique en C# avec le framework [Avalonia](https://avaloniaui.net/)**.  
L’objectif est d’afficher un **chart interactif et évolutif** représentant la charge énergétique ("Total Load") sur **différentes échelles de temps** :
- **Vue journalière** → Données dynamiques (API temps réel)
- **Vue mensuelle / annuelle** → Données historiques importées localement
- **Vue fonctionnelle** → Visualisation de **fonctions mathématiques dynamiques**
- **Affichage simultané de plusieurs séries temporelles** sur un même graphique

Le tout repose sur **LINQ**, des **extensions C# personnalisées**, et une **architecture MVVM** propre.

---

## ⚙️ Fonctionnalités principales

### 🔹 1. Vue journalière (temps réel)
- Données récupérées via l’API publique de l’ENTSO-E :  
  [https://transparency.entsoe.eu/load-domain/r2/totalLoadR2/show](https://transparency.entsoe.eu/load-domain/r2/totalLoadR2/show)
- Données agrégées par heure grâce à LINQ
- Rafraîchissement automatique chaque heure
- Affichage de plusieurs séries simultanées (ex. : charge prévue vs réelle)
- Aucun `for` utilisé — uniquement des requêtes LINQ

### 🔹 2. Vue mensuelle / annuelle (historique)
- Données chargées depuis un **fichier CSV/XLSX local**
- Possibilité de **basculer entre les vues Day / Month / Year**
- Données transformées et groupées (jour / mois / année)
- Vérification automatique de la cohérence des données
- **Gestion des erreurs d’importation** (fichier mal formé, colonnes manquantes)
- Message d’erreur utilisateur affiché dans l’UI
- Testée avec plusieurs fichiers CSV pour valider la robustesse

### 🔹 3. Vue fonctionnelle (math functions)
- Un onglet dédié permet de **basculer entre le mode "Séries" et le mode "Fonctions"**
- Trois fonctions mathématiques intégrées :
  - `f(x) = x²`
  - `f(x) = sin(x)`
  - `f(x) = x * sin(x)`
- Génération de points via **extensions C#** traduisant les fonctions en délégués (`Func<double, double>`)
- Visualisation graphique simultanée des 3 fonctions
- Labels, couleurs et axes ajustés dynamiquement

---

## 🧩 Architecture du projet

```
📁 DynamicEnergyChart
├── 📄 Program.cs
├── 📄 App.axaml / App.axaml.cs
├── 📁 ViewModels
│ ├── MainWindowViewModel.cs → Navigation entre vues (Day/Month/Year/Functions)
│ ├── ChartViewModel.cs → Données + logique du chart
│ ├── FunctionViewModel.cs → Gestion des fonctions mathématiques
├── 📁 Views
│ ├── MainWindow.axaml → Interface principale (onglets, boutons, chart)
│ ├── ChartView.axaml → Composant graphique multi-séries
│ ├── FunctionView.axaml → Vue dédiée aux fonctions
├── 📁 Services
│ ├── DataService.cs → Récupération API ENTSO-E
│ ├── CsvDataLoader.cs → Import CSV/XLSX avec gestion d’erreurs
│ ├── Extensions
│ ├── EnumerableExtensions.cs → Moyennes / transformations LINQ
│ ├── DateTimeExtensions.cs → Manipulation temporelle
│ ├── FunctionExtensions.cs → Conversion fonction → délégué C#
└── 📁 Assets
├── sample_day.csv
├── sample_monthly.xlsx
├── sample_yearly.csv
```

## 🧠 Technologies utilisées

| Composant | Description |
|------------|-------------|
| **Langage** | C# (.NET 8.0) |
| **Framework UI** | [Avalonia UI](https://avaloniaui.net/) |
| **Librairie graphique** | [LiveCharts2 for Avalonia](https://github.com/beto-rodriguez/LiveCharts2) |
| **Gestion CSV/XLSX** | [CsvHelper](https://joshclose.github.io/CsvHelper/) / [ClosedXML](https://github.com/ClosedXML/ClosedXML) |
| **Requêtes web** | `HttpClient` (async/await) |
| **LINQ** | Agrégation, filtrage, transformation |
| **Extensions C#** | Facilitation du traitement (fonctions, dates, moyennes) |
| **Compatibilité** | Desktop Windows classique |


## 🔄 Importation & transformation de données

### Étapes clés :
1. **Fenêtre de dialogue** pour choisir un fichier CSV :
   ```csharp
   var dialog = new OpenFileDialog { Filters = { new FileDialogFilter { Name = "CSV Files", Extensions = { "csv" } } } };
   var result = await dialog.ShowAsync(window);

2. **Parsing CSV** en mémoire via **CsvHelper**

Transformation LINQ :

var grouped = records
    .GroupBy(r => r.Timestamp.TruncateToHour())
    .Select(g => new { Time = g.Key, Value = g.Average(x => x.Load) });


3. **Gestion des erreurs** d’import

try {
    var data = CsvDataLoader.Load(filePath);
} catch (FormatException ex) {
    ShowError("Erreur d'import : fichier mal formé.");
}


4. Test sur plusieurs fichiers CSV pour **vérifier robustesse et cohérence**.
