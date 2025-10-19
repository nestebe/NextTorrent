# NextTorrent.Tests

Projet de tests unitaires et d'intégration pour le client BitTorrent NextTorrent.

## 📊 Couverture de Tests

**75 tests - 100% de réussite**

### Composants Testés

| Composant | Tests | Description |
|-----------|-------|-------------|
| **Bencode** | 17 | Encodage/décodage de structures Bencode |
| **TorrentFile** | 14 | Parsing et création de fichiers .torrent |
| **PieceSelector** | 18 | Stratégie de sélection rarest-first |
| **µTP (BEP 29)** | 17 | Protocole µTP et congestion LEDBAT |
| **Integration** | 9 | Tests d'intégration entre composants |

## 🚀 Exécuter les Tests

### Tous les tests
```bash
dotnet test NextTorrent.Tests
```

### Avec verbosité détaillée
```bash
dotnet test NextTorrent.Tests --logger "console;verbosity=detailed"
```

### Tests d'un composant spécifique
```bash
# Tests Bencode uniquement
dotnet test --filter "FullyQualifiedName~BencodeTests"

# Tests µTP uniquement
dotnet test --filter "FullyQualifiedName~UtpTests"

# Tests TorrentFile uniquement
dotnet test --filter "FullyQualifiedName~TorrentFileTests"
```

### Génération du rapport de couverture
```bash
dotnet test /p:CollectCoverage=true /p:CoverletOutputFormat=opencover
```

## 📁 Structure du Projet

```
NextTorrent.Tests/
├── BencodeTests.cs          # Tests Bencode encoding/decoding
├── TorrentFileTests.cs      # Tests parsing de fichiers .torrent
├── PieceSelectorTests.cs    # Tests sélection rarest-first
├── UtpTests.cs              # Tests protocole µTP (BEP 29)
├── IntegrationTests.cs      # Tests d'intégration
├── TestBase.cs              # Classe de base avec méthodes utilitaires
├── torrents/                # Fichiers .torrent de test
│   ├── sintel.torrent
│   └── ubuntu.torrent
└── tmp/                     # Répertoire temporaire pour tests
```

## 🧪 Types de Tests

### Tests Unitaires

Les tests unitaires testent des composants individuels en isolation :

- **BencodeTests** : Validation de l'encodage/décodage Bencode
- **UtpTests** : Tests des packets µTP et congestion control
- **PieceSelectorTests** : Tests de la stratégie de sélection

### Tests d'Intégration

Les tests d'intégration testent plusieurs composants ensemble :

- **TorrentFileTests** : Création et parsing complet de torrents
- **IntegrationTests** : Interaction PieceManager + PieceSelector

## 📝 Conventions de Tests

### Nommage
Les tests suivent la convention `MethodName_Scenario_ExpectedBehavior` :
```csharp
[Fact]
public void DecodeString_SimpleString_ReturnsCorrectValue()
```

### Structure AAA (Arrange-Act-Assert)
```csharp
[Fact]
public void Example_Test()
{
    // Arrange - Configuration initiale
    var value = new BencodeString("test");

    // Act - Exécution de l'action
    var result = BencodeEncoder.Encode(value);

    // Assert - Vérification du résultat
    result.Should().NotBeNull();
}
```

### Gestion des Ressources
Tous les tests utilisent la classe `TestBase` pour :
- **Répertoires temporaires** : `GetTempDirectory()` crée un dossier unique
- **Fichiers temporaires** : `GetTempFilePath()` génère un chemin unique
- **Nettoyage automatique** : `CleanupFile()` et `CleanupDirectory()`

Exemple :
```csharp
public class MyTests : TestBase
{
    [Fact]
    public void Test_WithTempFile()
    {
        var tempFile = GetTempFilePath(".txt");
        try
        {
            File.WriteAllText(tempFile, "content");
            // Test code...
        }
        finally
        {
            CleanupFile(tempFile);
        }
    }
}
```

## 🔧 Fichiers de Test

Le projet utilise de vrais fichiers .torrent pour les tests :

- **sintel.torrent** : Torrent single-file
- **ubuntu.torrent** : Torrent multi-file avec announce-list

Ces fichiers sont copiés automatiquement dans le répertoire de sortie lors de la compilation.

## 📦 Dépendances

- **xUnit** : Framework de tests
- **FluentAssertions** : Assertions fluides et expressives
- **NextTorrent.Core** : Bibliothèque principale testée

## 🎯 Ajouter de Nouveaux Tests

1. Créer une nouvelle classe de test héritant de `TestBase`
2. Ajouter des méthodes de test avec l'attribut `[Fact]`
3. Utiliser FluentAssertions pour les assertions
4. Nettoyer les ressources dans les blocs `finally`

Exemple :
```csharp
public class NewFeatureTests : TestBase
{
    [Fact]
    public void NewFeature_Scenario_ExpectedBehavior()
    {
        // Arrange
        var tempDir = GetTempDirectory();

        try
        {
            // Act
            // ...

            // Assert
            result.Should().BeTrue();
        }
        finally
        {
            CleanupDirectory(tempDir);
        }
    }
}
```

## 🐛 Tests Flaky

Les tests sont conçus pour être déterministes et fiables. Si un test échoue de manière intermittente :

1. Vérifier que les ressources sont correctement nettoyées
2. Vérifier qu'il n'y a pas de dépendances temporelles
3. Utiliser des valeurs fixes plutôt que aléatoires quand possible
4. Isoler le test en utilisant `GetTempDirectory()` pour chaque instance

## 📈 Métriques

- **Temps d'exécution** : ~130ms pour 75 tests
- **Couverture** : Tests unitaires et d'intégration
- **Fiabilité** : 100% de réussite

## 🤝 Contribuer

Lors de l'ajout de nouvelles fonctionnalités à NextTorrent.Core :

1. Ajouter les tests unitaires correspondants
2. Ajouter des tests d'intégration si nécessaire
3. Vérifier que tous les tests passent
4. Maintenir la couverture à 100%

## 📚 Ressources

- [xUnit Documentation](https://xunit.net/)
- [FluentAssertions Documentation](https://fluentassertions.com/)
- [BitTorrent BEP Specifications](https://www.bittorrent.org/beps/bep_0000.html)
