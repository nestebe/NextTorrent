# NextTorrent.Avalonia

Interface graphique moderne et cross-platform pour NextTorrent, construite avec Avalonia UI.

## 🎨 Design

L'interface suit une maquette moderne avec un thème sombre et des couleurs pastel :

### Palette de couleurs
- **PRIMARY** : #ABD5F9 (Bleu clair)
- **SECONDARY** : #A6C0F1 (Bleu)
- **TERTIARY** : #C6A5F1 (Violet)
- **QUATERNARY** : #A6F1C9 (Vert)

### Thème sombre
- **Background Primary** : #1A1A1A
- **Background Secondary** : #2A2A2A
- **Background Tertiary** : #3A3A3A

## ✨ Fonctionnalités

### Dashboard
- 📊 **Statistiques en temps réel** :
  - Bytes uploaded
  - Bytes downloaded
  - Espace disque utilisé
- 🎯 **Zone Drag & Drop** pour ajouter facilement des fichiers .torrent
- 📁 **Bouton Browse** pour sélectionner des fichiers torrent

### Liste des Torrents
- 📋 **Affichage des torrents actifs** avec :
  - Nom du fichier
  - Taille totale
  - Vitesse de téléchargement
  - Temps restant estimé
  - Barre de progression visuelle
- 🎮 **Actions disponibles** :
  - ▶️ Start/Pause
  - 🗑️ Delete
  - 🔗 Share

### Navigation
- 🎯 **Sidebar avec icônes** :
  - Dashboard
  - Torrents
  - Search
  - Settings
  - Help & Support
- 🔍 **Barre de recherche** en haut de page

## 🏗️ Architecture

### Structure du projet
```
NextTorrent.Avalonia/
├── Models/
│   └── TorrentDownload.cs        # Modèle d'un torrent actif
├── Services/
│   └── TorrentService.cs         # Service de gestion des torrents
├── ViewModels/
│   ├── MainWindowViewModel.cs    # Navigation entre vues
│   ├── DashboardViewModel.cs     # Stats et dashboard
│   ├── TorrentListViewModel.cs   # Liste des torrents
│   └── TorrentItemViewModel.cs   # Torrent individuel
├── Views/
│   ├── MainWindow.axaml          # Fenêtre principale
│   ├── DashboardView.axaml       # Vue Dashboard
│   └── TorrentListView.axaml     # Vue Liste
└── Styles/
    ├── Colors.axaml              # Palette de couleurs
    └── CustomStyles.axaml        # Styles personnalisés
```

### Pattern MVVM
L'application suit le pattern MVVM (Model-View-ViewModel) :
- **Models** : Représentent les données (TorrentDownload)
- **ViewModels** : Logique de présentation et commandes
- **Views** : Interface utilisateur en XAML

### Service Pattern
`TorrentService` est un singleton qui :
- Gère la liste des torrents actifs
- Fournit les stats globales
- Permet d'ajouter/supprimer des torrents
- Intègre avec NextTorrent.Core

## 🚀 Utilisation

### Lancer l'application
```bash
dotnet run --project NextTorrent.Avalonia
```

### Ajouter un torrent
Trois méthodes disponibles :
1. **Drag & Drop** : Glisser un fichier .torrent sur la zone de drop
2. **Browse** : Cliquer sur "Browse" dans le dashboard
3. **Drag anywhere** : Glisser un fichier .torrent n'importe où dans l'app

### Gérer les torrents
- **Start/Pause** : Cliquer sur le bouton avec trois points
- **Delete** : Cliquer sur l'icône de corbeille
- **Share** : Cliquer sur l'icône de partage

## 🔌 Intégration avec NextTorrent.Core

L'application utilise NextTorrent.Core pour :
- **Parser les fichiers .torrent** via `TorrentFile.Load()`
- **Gérer les pieces** via `PieceManager`
- **Calculer les hash** et vérifier l'intégrité

### Exemple d'ajout de torrent
```csharp
var torrentFile = TorrentFile.Load(filePath);
var download = new TorrentDownload(torrentFile, downloadPath);
TorrentService.Instance.ActiveTorrents.Add(download);
```

## 🎯 Fonctionnalités à venir

- [ ] **Peer connections** : Connexion aux peers pour le téléchargement réel
- [ ] **DHT support** : Découverte de peers via DHT (BEP 5)
- [ ] **µTP support** : Utilisation du protocole µTP (BEP 29)
- [ ] **Settings page** : Configuration des paramètres
- [ ] **Search functionality** : Recherche de torrents
- [ ] **Notifications** : Notifications pour les événements importants
- [ ] **Bandwidth graphs** : Graphiques de bande passante
- [ ] **File priority** : Priorité de téléchargement par fichier

## 🛠️ Technologies

- **Avalonia UI 11.x** : Framework UI cross-platform
- **CommunityToolkit.Mvvm** : Helpers MVVM
- **NextTorrent.Core** : Logique BitTorrent
- **.NET 9** : Runtime

## 📦 Build

### Build en mode Release
```bash
dotnet build NextTorrent.Avalonia -c Release
```

### Publish pour Windows
```bash
dotnet publish NextTorrent.Avalonia -c Release -r win-x64 --self-contained
```

### Publish pour Linux
```bash
dotnet publish NextTorrent.Avalonia -c Release -r linux-x64 --self-contained
```

### Publish pour macOS
```bash
dotnet publish NextTorrent.Avalonia -c Release -r osx-x64 --self-contained
```

## 📝 Notes de développement

- L'application utilise le **DataContext binding** pour lier les ViewModels aux Views
- Les **commandes** sont implémentées avec `RelayCommand` de CommunityToolkit.Mvvm
- Le **drag & drop** est géré nativement par Avalonia
- Les **styles** sont définis globalement et peuvent être réutilisés
- Le **TorrentService** est thread-safe avec `ObservableCollection`

## 🤝 Contribution

Pour contribuer :
1. Créer une nouvelle branche pour la fonctionnalité
2. Suivre le pattern MVVM existant
3. Ajouter des tests si nécessaire
4. Vérifier que le build passe sans warnings

## 📄 License

Ce projet fait partie de NextTorrent.
