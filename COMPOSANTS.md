# Composants de TwinPanel

Tout ce que TwinPanel utilise et qui ne vient pas de nous, ainsi que le plan de nos propres modules.
**À mettre à jour à chaque ajout, retrait ou changement de version** (le journal note aussi chaque changement).

Dernière mise à jour : 02/12/2026 (Windows 0.8.14 ; Linux 0.1.18).

---

## 1. Plateforme

| Composant | Version | Licence | Rôle |
|---|---|---|---|
| .NET (SDK et runtime) | 10.0 (SDK 10.0.403) | MIT | Langage C#, bibliothèques de base, compilation. Version à support long (jusqu'à fin 2028). |

---

## 2. Bibliothèques livrées avec l'application

### Choisies directement (dans les fichiers `.csproj`)

| Composant | Version | Licence | Rôle dans TwinPanel | Pourquoi ce choix |
|---|---|---|---|---|
| **Avalonia** | 12.1.4 | MIT | Toute l'interface graphique (fenêtres, listes, boutons, thèmes). | Multiplateforme (Windows maintenant, Linux plus tard), proche de WPF, communautaire. La version 12 existe : migration prévue plus tard. |
| Avalonia.Desktop | 12.1.4 | MIT | Lancement de l'application sur ordinateur (Windows, Linux, macOS). | Fait partie d'Avalonia. |
| Avalonia.Themes.Fluent | 12.1.4 | MIT | Style moderne, thème clair / sombre / système. | Fait partie d'Avalonia. |
| Avalonia.Controls.DataGrid | 12.1.2 | MIT | Les listes de fichiers à colonnes (panneaux, recherche, synchronisation). | Composant officiel d'Avalonia, numéroté à part depuis la version 12. |
| Avalonia.Controls.ColorPicker | 12.1.4 | MIT | Roue chromatique des sélecteurs de couleur (couleurs des fichiers, icônes des disques). | Composant officiel d'Avalonia, même version ; aucune autre dépendance. |
| Avalonia.Fonts.Inter | 12.1.4 | MIT (paquet) ; police Inter : SIL Open Font License 1.1 | Police de l'interface. | Lisible, libre, identique sur tous les systèmes. |
| **CommunityToolkit.Mvvm** | 8.4.0 | MIT | Génère automatiquement le code répétitif des écrans (propriétés, commandes). | Standard de la .NET Foundation, sans dépendance. |
| **SharpCompress** | 0.48.1 | MIT | **Lecture** des archives zip, 7z, rar, gz seul, bz2, xz (afficher, extraire, tester). Les .tar / .tar.gz sont lus par .NET (plus fiable). | Seule bibliothèque libre et mûre qui lit 7z et rar en .NET. Version ≥ 0.48.0 obligatoire : corrige la faille « zip slip » CVE-2026-44788. |
| **SharpZipLib** | 1.4.2 | MIT | **Écriture** des zip chiffrés en AES-256 (création, modification d'un zip chiffré). |
| **SSH.NET** | 2026.0.0 | MIT | Connexions **SFTP** et **SCP** (lot 6) et terminal sur les serveurs : authentification par mot de passe, clé ou « clavier interactif », proxy, serveurs de rebond (8 à la suite au plus), vérification de la clé de chaque serveur. | Bibliothèque SSH libre la plus utilisée en .NET. Version 2026.0.0 obligatoire : toutes les précédentes ont des failles (dont CVE-2026-48798 et CVE-2026-85756 sur SCP). |
| **FluentFTP** | 55.1.0 | MIT | Connexions **FTP** et **FTPS** (explicite / implicite), mode passif / actif, proxy. | Référence du FTP en .NET, sans aucune dépendance. 55.1.0 : le certificat est aussi vérifié sur les connexions de données (faille corrigée). |
| System.Security.Cryptography.ProtectedData | 10.0.0 | MIT (Microsoft) | Chiffrement des mots de passe enregistrés avec le compte Windows (**DPAPI**). | Fourni par Microsoft, c'est la méthode standard de Windows. |
| **MediaInfo.Core.Native** | 26.10.0 | BSD-2 (MediaArea) | Bibliothèque native MediaInfo (libmediainfo, avec libcurl, libssh2, OpenSSL et Brotli) : codecs, pistes, langues, HDR / Dolby Vision. Appelée directement par `Core/Media/MediaInfoLib.cs`. | Référence de l'analyse des médias, utilisée par la plupart des lecteurs. |
| **z440.atl.core** (ATL .NET) | 7.19.0 | MIT | Lecture et écriture des tags des musiques (MP3, FLAC, M4A, OGG, Opus, WMA…) et des MP4 ; débit, fréquence, durée. | Pur .NET, très complet, mis à jour régulièrement (MIT plutôt que la LGPL de TagLib#). |
| **MetadataExtractor** | 2.9.3 | Apache-2.0 | Lecture de l'EXIF / XMP / GPS des photos (avec XmpCore, licence BSD d'Adobe). | Référence en .NET pour lire les métadonnées d'images. |
| **PdfPig** | 0.1.16 | Apache-2.0 (parties BSD de PDFBox / FontBox et d'Adobe, voir THIRD-PARTY-NOTICES) | Texte des PDF pour la recherche de texte (Alt+F7), ajouté le 14/11/2026. | Écrit entièrement en .NET, sans dépendance ni DLL native. |
| **Svg.Skia** | 5.1.1 | MIT | Dessin des icônes SVG des thèmes Linux (option « Vraies icônes du système »). Livré aussi sous Windows, où il ne sert pas. | Repose sur Skia, déjà utilisé par Avalonia. 5.1.1 : dernière version sur SkiaSharp 3, celui d'Avalonia 12 (5.2 exige SkiaSharp 4). |

### Installées automatiquement avec Avalonia (dépendances indirectes)

| Composant | Version | Licence | Rôle |
|---|---|---|---|
| Avalonia.Win32 / Avalonia.X11 / Avalonia.Native / Avalonia.FreeDesktop / Avalonia.FreeDesktop.AtSpi | 12.1.4 | MIT | Liaison avec Windows / Linux (X11) / macOS / bureaux Linux. |
| Avalonia.Skia | 12.1.4 | MIT | Dessin de l'interface via Skia. |
| Avalonia.HarfBuzz | 12.1.4 | MIT | Mise en forme du texte pour Avalonia. |
| Tmds.DBus.Protocol | 0.94.1 | MIT | Communication D-Bus (utilisée par Avalonia **sous Linux** seulement). Amenée par Avalonia ; plus besoin d'imposer une version. |
| Avalonia.Themes.Simple, Avalonia.Controls.ColorPicker, Avalonia.Remote.Protocol | 12.1.4 | MIT | Éléments internes d'Avalonia (non utilisés directement). |
| Avalonia.Angle.Windows.Natives | 2.1.27548 | BSD-3 (ANGLE, Google) | Rendu graphique accéléré sous Windows. |
| SkiaSharp (+ NativeAssets) | 3.119.4 | MIT ; moteur Skia : BSD-3 | Moteur de dessin 2D. |
| HarfBuzzSharp (+ NativeAssets) | 8.3.1.3 | MIT ; HarfBuzz : licence « Old MIT » | Mise en forme du texte (accents, écritures complexes). |
| BouncyCastle.Cryptography | ≥ 2.7.0 (amenée par SSH.NET) | MIT | Algorithmes cryptographiques de SSH ; sert aussi à **créer** les clés Ed25519. |
| Microsoft.Extensions.Logging.Abstractions | ≥ 8.0.3 (amenée par SSH.NET) | MIT | Interface de journalisation : reçoit les traces de SSH.NET en mode dépannage (`Diagnostics/ProtocolTrace.cs`). |
| Microsoft.Extensions.DependencyInjection.Abstractions | 8.0.2 (amenée par Logging.Abstractions) | MIT | Élément interne (inutilisé par TwinPanel). |
| Ude.NetStandard | 1.2.0 (amenée par ATL .NET) | MPL-1.1 (ou GPL / LGPL au choix) | Détection de l'encodage des textes pour ATL. Livrée sans modification ; code source : https://github.com/yinyue200/ude. |
| MicroCom.Runtime | 0.11.6 | MIT | Appels système natifs (interne à Avalonia). |
| ShimSkiaSharp, Svg.Model, Svg.Animation, Svg.SceneGraph | 5.1.1 (amenées par Svg.Skia) | MIT | Éléments internes de Svg.Skia. |
| Svg.Custom | 5.1.1 (amenée par Svg.Skia) | Ms-PL | Lecture des fichiers SVG (dérivé de SVG.NET). Livrée sans modification ; licence reproduite dans `THIRD-PARTY-NOTICES.md`. |
| ExCSS | 4.3.1 (amenée par Svg.Custom) | MIT | Lecture des styles des fichiers SVG. |
| **Avalonia.BuildServices** | 11.3.2 | MIT | ⚠️ Envoie des **statistiques anonymes de compilation** à l'équipe Avalonia (pas pendant l'utilisation de TwinPanel). Désactivable : variable d'environnement `AVALONIA_TELEMETRY_OPTOUT=1`. |

---

## 3. Parties de .NET utilisées (rien à installer en plus)

| Partie de .NET | Utilisée pour |
|---|---|
| `System.IO.Compression` (ZipArchive, GZipStream) | **Créer** les archives .zip et .tar.gz (Alt+F5). |
| `System.Formats.Tar` | **Créer et lire** les archives .tar et .tar.gz / .tgz. |
| `System.Text.Json` | Réglages (`%APPDATA%\TwinPanel\settings.json`). |
| `System.Security.Cryptography` (MD5, SHA-1, SHA-256) | Sommes de contrôle, recherche de doublons. |
| `System.Threading.Channels` | Résultats de recherche qui arrivent au fur et à mesure. |
| `Microsoft.VisualBasic.FileIO` | Envoi à la **corbeille** de Windows (F8). |
| `FileSystemWatcher` | Mise à jour automatique des panneaux quand un fichier change. |
| `System.Net.Http` (HttpClient) | Client **WebDAV** fait maison (Nextcloud, NAS…) : PROPFIND, GET, PUT, MKCOL, MOVE, DELETE. |
| `System.Security.Cryptography` (AesGcm, PBKDF2, SHA-256, HMAC-SHA1) | Coffre des secrets (mot de passe maître), empreintes des serveurs, lecture des noms hachés de `known_hosts`. |
| `System.Xml.Linq` | Réponses WebDAV, import FileZilla. |
| `Microsoft.Win32.Registry` | Import des sessions WinSCP et PuTTY (lecture seule). |
| `System.Security.AccessControl`, `System.Security.Principal` (FileSystemAclExtensions, NTAccount, SecurityIdentifier) | Fenêtre Propriétés sous Windows : propriétaire, héritage, autorisations NTFS (lire, ajouter, modifier, retirer). |
| `File.GetUnixFileMode` / `SetUnixFileMode` | Droits des fichiers du disque local sous Linux / macOS. |
| `advapi32.dll` (OpenProcessToken, AdjustTokenPrivileges — fonctions de Windows) | Activer les privilèges « prendre possession » / « restaurer » d'un administrateur pour changer le propriétaire d'un fichier. |
| `shell32.dll` (SHGetFileInfo), `user32.dll` / `gdi32.dll` (GetIconInfo, GetDIBits — fonctions de Windows) | Vraies icônes de Windows dans les panneaux (option) et icône des programmes dans « Parcourir… ». Lecture seule, sur un fil à part. |
| `System.Diagnostics.Process` | Lancer l'éditeur, la visionneuse externe, cmd.exe, l'application associée. |

---

## 4. Outils de test (servent à vérifier le code, **jamais livrés** avec TwinPanel)

| Composant | Version | Licence | Rôle |
|---|---|---|---|
| xUnit (xunit, xunit.assert, xunit.core…) | 2.9.2 | Apache 2.0 | Cadre des tests automatiques (`build.bat` les lance). |
| xunit.runner.visualstudio | 2.8.2 | Apache 2.0 | Lancement des tests par `dotnet test`. |
| Microsoft.NET.Test.Sdk (+ TestPlatform, CodeCoverage) | 17.12.0 | MIT | Infrastructure de test de .NET. |
| Newtonsoft.Json (indirect) | 13.0.1 | MIT | Utilisé par l'outil de test (13.0.1 = version sans la faille connue des versions plus anciennes). |

---


### Fabrication de l'installateur (sur le PC de développement seulement, jamais livré)

| Outil | Version | Licence | Rôle |
|---|---|---|---|
| Version portable | — | — | Programme publié en un seul fichier (`PublishSingleFile`) ; bibliothèques natives dans `lib\`, retrouvées par `App/NativeLibraries.cs` (installateur et portable). `build-installer.bat` fabrique aussi `TwinPanel-Portable-x.y.z.zip` (documents dans `Documents\`) (même programme + `installer/portable/portable.txt`, explication en français et en anglais), avec `installer/portable/make-zip.ps1`. |
| Inno Setup | 7.1.1 | Gratuit pour un usage non commercial (licence payante demandée aux utilisateurs commerciaux) | Assemble `TwinPanel-Setup-x.y.z.exe` à partir de `installer/TwinPanel.iss` (lancé par `build-installer.bat`). L'installateur produit ne dépend pas d'Inno Setup. |
| Pillow (Python) | 12.0.0 | MIT-CMU (permissive) | Fabrique une fois les images de l'installateur (`installer/images/make-images.py`) : bande de l'accueil (logo, nom, petite capture `docs/screenshots/windows-fr.png` / `windows-en.png`, une image par réglage d'affichage, en français et en anglais) et logo du bandeau des pages suivantes. Seules les images produites vont dans l'installateur ; le bandeau bleu foncé et son trait jaune sont faits dans le `[Code]` de `installer/TwinPanel.iss` (installation et désinstallation). |

## 5. Programmes externes appelés (non inclus, présents ou non sur le PC)

| Programme | Quand | Si absent |
|---|---|---|
| Bloc-notes (`notepad.exe`) | F4 par défaut. | Toujours présent sous Windows. |
| Éditeur choisi (VSCodium, Notepad++, …) | F4 si choisi dans Outils → Éditeur et visionneuse. Seuls les éditeurs **réellement installés** sont proposés. | Message clair, ouverture dans le Bloc-notes, proposition de revenir au Bloc-notes. |
| Visionneuse externe | F3 si choisie. | Retour à la visionneuse intégrée. |
| `cmd.exe` | Ligne de commande en bas de la fenêtre. | — |
| PowerShell, PowerShell 7, `cmd.exe`, WSL | Terminal intégré (F12), au choix dans Options → Terminal. Seuls les programmes **réellement installés** sont proposés. | Repli sur PowerShell, puis sur `cmd.exe`. |
| Application associée par Windows | Entrée sur un fichier, Alt+F3. | Message d'erreur de Windows affiché proprement. |
| `xdg-open` (Linux) | Entrée sur un fichier, Alt+F3. Choisit le programme d'après le type du fichier, sans jamais lancer un fichier marqué exécutable. | Message d'erreur. Recommandé par le paquet `.deb`. |
| Shell du compte, `$SHELL` (Linux) | Terminal intégré (F12). | Repli sur `/bin/bash`, puis `/bin/sh`. |
| Shell du compte (Linux) | Ligne de commande en bas de la fenêtre : la commande est tapée dans un nouvel onglet du terminal intégré, où l'on voit son résultat. Terminal intégré désactivé : le terminal du bureau lance `/bin/sh -c …`, qui reste ouvert. | — |
| Terminal du bureau (Linux) : `x-terminal-emulator`, sinon Ptyxis, GNOME Terminal, Console (`kgx`), Konsole, Xfce, xterm | Terminal externe. Chacun reçoit le dossier et la commande avec ses propres options (`Customization/DesktopTerminal.cs`) : Ptyxis, le terminal de GNOME sous Fedora et Ubuntu, ne comprend pas `-e`. | Message clair, choix d'un autre programme dans les Options. |
| `secret-tool` (Linux, paquet `libsecret-tools`) | Coffre : garde une clé dans le trousseau du bureau. Recommandé par le paquet `.deb` ; paquet `libsecret` sous Fedora, recommandé par le `.rpm`. | Le coffre demande un mot de passe maître. |
| `lpstat`, `lp` (Linux, système d'impression CUPS) | Impression. | Message « Aucune imprimante n'est installée ». |
| `xdg-email` (Linux, paquet `xdg-utils`) | Partager → Par courriel : la messagerie du bureau s'ouvre, fichiers joints. | Choix absent. |
| `kdeconnect-cli` (Linux, KDE Connect) | Partager → vers un appareil relié (téléphone, autre ordinateur). | Choix absent ; s'il n'y a ni courriel ni KDE Connect, message clair. |
| Partage de Windows (DataTransferManager, composant de Windows 10 / 11) | Partager… sous Windows : fenêtre de partage de Windows (partage à proximité, courrier, applications). Appelé directement par `Services/WindowsShare.cs`, **sans bibliothèque** (la projection `Microsoft.Windows.SDK.NET`, 25 Mo et sous licence du SDK Windows, a été écartée). | Message avec le code d'erreur de Windows. |

---

### Outils médias facultatifs (installés par l'utilisateur, jamais fournis)

| Programme | Licence | Utilisé pour |
|---|---|---|
| mkvpropedit (MKVToolNix) | GPL-2.0 | Titre, langue, nom et drapeaux des pistes d'un MKV, sans réécrire le fichier. |
| exiftool (Phil Harvey) | Artistic / GPL | Écriture de l'EXIF des photos (date, auteur, copyright, description, GPS). |

## 6. Éléments faits maison (aucune ressource externe)

- **Icônes** : toutes dessinées pour le projet en tracés vectoriels (fichier `App.axaml` et `Converters/IconConverters.cs`). Aucun pack d'icônes externe. Option « Vraies icônes de Windows » : celles du système de l'utilisateur, lues à l'affichage (rien n'est copié dans TwinPanel).
- **Code** : écrit entièrement pour TwinPanel. On s'inspire du **comportement** de Total Commander (raccourcis, ergonomie), **jamais de son code**.
- **Couleurs et thème** : définis dans `App.axaml`.
- **Traduction et guide** : moteur de traduction (`Core/Localization`), textes anglais, lecteur du guide, écrits pour TwinPanel, sans bibliothèque ajoutée.
- **Synchronisation de la configuration** : fichier chiffré écrit pour TwinPanel (AES-256-GCM, clé tirée de la phrase secrète par PBKDF2-SHA256, 600 000 tours), avec les fonctions de .NET, sans bibliothèque ajoutée.
- **Terminal intégré** : analyse du flux, écran virtuel, clavier, souris et affichage écrits pour TwinPanel, sans bibliothèque de terminal. Il repose sur ConPTY, la console virtuelle fournie par Windows (Windows 10 version 1809 ou plus récent), et sur SSH.NET pour les serveurs. Le texte défilant reste en mémoire : il n'est jamais écrit sur le disque ni dans un journal.
- **Glisser-déposer sous Linux en session Wayland** : TwinPanel tourne par XWayland, et KWin affiche le curseur « interdit » pendant tout glissement du système entre fenêtres XWayland (`Qt::ForbiddenCursor` tant qu'aucune cible Wayland n'accepte). TwinPanel utilise donc le glissement interne d'Avalonia (`InWindowDragSource`) : curseurs de copie et de déplacement corrects, mais on ne peut plus lâcher dans une autre application. L'inverse reste possible. En session X11 et sous Windows, rien ne change.
- **Client WebDAV, coffre des secrets, gestion des serveurs connus, imports, écriture des clés Ed25519 au format OpenSSH** : écrits pour TwinPanel.

---

## 7. Télémétrie et vie privée

- **TwinPanel lui-même n'envoie rien** sur Internet, sauf vers les serveurs auxquels **tu** te connectes (lot 6).
- Fichiers des connexions dans `%APPDATA%\TwinPanel` : `connections.json` (liste, **sans aucun secret**), `secrets.dat` (mots de passe, phrases de passe et clés privées, **chiffrés**), `known_hosts.json` (empreintes des serveurs acceptés). Le `known_hosts` d'OpenSSH est lu, jamais modifié.
- À la **compilation** seulement :
  - Avalonia.BuildServices (voir plus haut) : désactiver avec `AVALONIA_TELEMETRY_OPTOUT=1` ;
  - le SDK .NET : désactiver avec `DOTNET_CLI_TELEMETRY_OPTOUT=1`.
  Pour couper les deux définitivement sous Windows : Paramètres → Système → Informations système → Paramètres système avancés → Variables d'environnement → Nouvelle variable utilisateur, puis relancer le terminal.

---

## 8. Licence de TwinPanel

Les licences des bibliothèques livrées sont **permissives** (MIT, BSD, Apache 2.0, SIL OFL, licence curl), sauf **Ude.NetStandard**, sous **MPL-1.1** : cette licence s'applique à ce fichier, livré sans modification, avec sa mention et le lien vers son code source. Il faut garder les mentions de copyright de toutes ces bibliothèques — elles sont reproduites dans `THIRD-PARTY-NOTICES.md` et listées dans **À propos → Bibliothèques utilisées et leurs licences** (données : `Core/About/ThirdPartyComponents.cs`).

**TwinPanel lui-même : Licence TwinPanel 1.1** (fichier `LICENSE`, contrat écrit pour le projet ; © 2026 Georges Christophe, chrypox ; contact admin@chrypox.be) — gratuit, non commercial (usage en entreprise permis), partage de la version d'origine seulement, modification pour soi permise mais pas de diffusion, plugins gratuits permis, corrections par « Issue », droit belge. Symbole original : `logo/licence/`. Ce n'est pas une licence Creative Commons (Creative Commons déconseille ses licences pour le logiciel et interdit son nom / logo pour une licence modifiée). Rappel en tête de chaque fichier de code ; page à accepter dans l'installateur ; texte complet dans « À propos ».

---

## 9. Plan des modules internes

### `src/TwinPanel.Core` — la logique, sans interface (testable)

| Dossier / fichier | Rôle |
|---|---|
| `FileEntry.cs`, `FileCategory.cs`, `DirectoryReader.cs` | Description d'un fichier, type (image, vidéo…), lecture d'un dossier. |
| `FileOperations.cs` | Copier, déplacer (progression, pause, conflits), renommer, créer, supprimer (corbeille). |
| `Sources/` | `IFileSource` : ce qu'un panneau peut afficher. `LocalFileSource` (disques), `FileSourceRegistry` (choix de la source). Les plugins s'y brancheront (lot 8). |
| `Archives/` | `ArchiveEditor` (modifier une archive : réécrire, vérifier, remplacer), `ArchivePasswords` (mots de passe en mémoire, copies déchiffrées), `EncryptedZip` (écriture AES-256), `ArchivePath` (chemins « dans » une archive), `ArchiveIndex` (contenu mis en cache), `ArchiveFileSource` (archive vue comme un dossier), `ArchiveService` (extraire avec protection zip slip, tester, créer zip / tar / tar.gz). |
| `DiskSpace.cs` | Place libre, reconnaître un disque plein, messages (avant et pendant une copie). |
| `DiskUsage.cs` | Capacité d'un disque (total, libre, part utilisée) : disques du PC et partages réseau (`GetDiskFreeSpaceExW` sous Windows, point de montage sous Linux), SFTP (`statvfs`, sinon `df`), SCP (`df -Pk`), WebDAV (quota RFC 4331) ; interface `IServerDiskSpace`. Affichée en bas des panneaux, sous les disques de la barre et dans la vue « Ce PC » (`FilePanelViewModel.Disks.cs`). |
| `TransferGate.cs` | Nombre de transferts en même temps, ordre d'arrivée, une seule opération par archive ; choix des lignes de progression. |
| `Settings/AppPaths.cs` | Dossier des réglages, en un seul endroit : `%APPDATA%\TwinPanel` (installé) ou `Data\` à côté du programme (version portable, repérée par `portable.txt`) ; copie temporaire si ce dossier est en lecture seule ; reprise des réglages de la version installée (jamais le coffre) ; `PortableDataProtector` : coffre avec mot de passe maître seulement. |
| `Settings/AppSettings.cs` → `UiSizes` | Taille de l'interface (60 à 200 %), taille des icônes des fichiers (16, 20, 24, 32), hauteur des lignes qui suit le texte et les icônes ; `FileEntry.LooksHidden` : élément caché ou système, estompé dans les panneaux et la recherche. App : `Services/UiScaling.cs` pose une mise à l'échelle sur le contenu de chaque fenêtre (menus et infobulles la reprennent par `InheritsTransform`), appliquée tout de suite. |
| `Settings/TabPositions.cs` | Remettre les onglets de serveur à leur rang à la réouverture. |
| `Navigation/` | Tri, historique précédent / suivant, dossiers récents (`RecentFolders`, fichier `history.json`), fil d'Ariane. |
| `Navigation/PathCompletion.cs` | Complétion d'un chemin par Tab (dossiers seulement, tour des possibilités, Maj+Tab). Côté appli : `Views/PathField.cs` (Tab dans les cases de chemin, bouton « … », dossiers des serveurs ouverts). |
| `Remote/RemoteFolderPick.cs` | Fenêtre de choix d'un dossier sur un serveur (bouton « … » avec un chemin `sftp://…`) : dossier de départ (le chemin écrit, sinon son parent), morceaux cliquables du chemin, tri des sous-dossiers, nom d'un nouveau dossier. Côté appli : `Views/FolderPicker.cs` (la fenêtre, commune au PC et aux serveurs, interface `IRemoteFolderAccess`) et `MainWindowViewModel.Remote.cs` (`RemoteFolderAccess` : lecture, création, liste des serveurs, connexion fermée rouverte). |
| `Navigation/FolderPick.cs` | Même fenêtre, côté PC : endroits de gauche (favoris, dossiers habituels, disques ; sous Linux le dossier personnel et les disques montés, sans « / »), morceaux du chemin, parent, sous-dossiers (cachés signalés), nom d'un nouveau dossier. |
| `Navigation/TabTitle.cs` | Nom de la pastille d'un onglet : nom personnel, sinon dossier verrouillé (gardé même ailleurs), sinon dossier affiché. |
| `Navigation/TransferCursor.cs` | Curseur après une copie / un déplacement : même dossier (PC ou serveur), ligne suivante si l'élément a disparu, premier élément arrivé. |
| `Remote/OneAtATimePrompts.cs` | Serveurs connectés en même temps au démarrage : leurs questions (empreinte, mot de passe, phrase secrète, mot de passe maître) une à la fois ; mot de passe maître demandé une seule fois. |
| `About/DownloadCount.cs` | « À propos » : total des téléchargements pour le système utilisé (Windows : `.exe` ; Linux : `.deb`, `.rpm`, AppImage), toutes Releases, lu sur l'API publique de GitHub (sans compte ; seul l'en-tête « TwinPanel » est envoyé ; 5 s au plus par page). |
| `About/ReleaseNotes.cs` | « À propos » → Nouveautés de cette version : corrections de bug et nouvelles fonctionnalités, à réécrire à chaque version. |
| `Updates/` | Mises à jour : `AppVersion` (ordre des versions), `UpdateFeed` (Releases GitHub, canal, téléchargement, taille et SHA-256), `UpdateManifest` / `UpdateSignature` (liste signée ECDSA P-256, clé publique `update-public-key.pem`), `PortableSwap` (remplacement du portable), `LinuxPackageInstall` (pkexec), `UpdateTarget` (sorte d'installation), `UpdateSettings` (`updates.json`, propre à la machine). Côté appli : `Services/UpdateService.cs`, `MainWindowViewModel.Updates.cs`. Outil de l'auteur, jamais livré : `tools/TwinPanel.ReleaseSigner` (`creer-cle.bat`, `signer-version.bat`). |
| `Selection/MaskMatcher.cs` | Masques `*.jpg;*.png \| *.tmp`. |
| `Operations/` | Taille des dossiers, renommage multiple (masques, compteur, regex, annulation). |
| `Journal/` | Journal des opérations (`operations-journal.jsonl` dans le dossier des réglages, une ligne JSON au début et à la fin de chaque opération, 90 jours) : `JournalEntry` (une opération, chemins de panneau, jamais de secret), `OperationJournal` (écriture, relecture, ménage), `JournalText` (textes, recherche sans accents, filtres, emplacement à ouvrir), `JournalUndo` (annulation prudente : remise en place sans rien écraser, noms échangés par noms provisoires, dossier / fichier créé retiré seulement s'il est vide ; `LocalJournalPlace` pour le PC). Côté appli : `MainWindowViewModel.Journal.cs` (lignes notées, Ctrl+J, Ctrl+Z, `RemoteJournalPlace` pour un serveur), `OperationManager` (début et fin des opérations en file), `Views/JournalWindow.cs` (la fenêtre). |
| `Search/` | Recherche (nom, texte, taille, date), doublons, vue à plat (`FlatListing`) ; `DocumentText` : vrai texte des PDF, epub, Word, Excel, PowerPoint, OpenDocument. |
| `Trash/` | Corbeille lue directement : Windows (`$Recycle.Bin\<SID du compte>`, fiches `$I` versions 1 et 2) et Linux (corbeille du dossier personnel et des autres disques `.Trash-uid` / `.Trash/uid`, fiches `.trashinfo`, tailles `directorysizes` contrôlées par leur date) : liste, restauration, suppression définitive ; `RecycleBinFileSource` : le panneau « Corbeille » (`trash:`). |
| `Compare/SyncProfiles.cs` | Profils de synchronisation (`SyncProfile`, `sync-profiles.json`, sans secret). |
| `Compare/AutoSync.cs` | Synchronisation automatique : `AutoSyncPlanner` (quoi copier : rien n'est supprimé, un élément supprimé d'un côté n'est pas recréé, un fichier modifié des deux côtés est laissé et signalé, fichiers `.twinpanel-part` ignorés), `SyncSnapshot` / `AutoSyncStateStore` (mémoire de l'état des deux côtés après chaque passage, dossier `sync-state` à côté des réglages, un fichier par paire de dossiers et filtre), `AutoSyncRunner` (un passage : comparer, décider, copier, retenir). Côté appli : `Services/AutoSyncService.cs` (surveillance des dossiers du PC avec quelques secondes de calme, vérification toutes les N minutes, attente d'un serveur fermé, pause) et `MainWindowViewModel.AutoSync.cs` (indicateur « Synchro auto », journal des opérations). |
| `Diagnostics/AppLog.cs` | Journal de fonctionnement : `AppLog` (Info, Error, Detail seulement en mode dépannage, Exception), `AppLogFile` (un fichier `twinpanel-AAAA-MM-JJ.log` par jour dans le dossier `journaux` à côté des réglages, 60 jours, 50 Mo au plus), `LogScrubber` (retire chemins, adresses, e-mails et noms protégés : utilisateur, PC, fiches de connexion ; repères anonymes « serveur SFTP #3fa2 »). `Diagnostics/BugReport.cs` : fiche de bug complète (résumé, étapes, résultats, fréquence, environnement, réglages modifiés, journal replié) et adresse de la page « New issue » de GitHub, préremplie (6 000 caractères au plus). `Diagnostics/SettingsSummary.cs` : réglages différents de ceux d'origine (cases, choix et nombres seulement). `Diagnostics/ProtocolTrace.cs` : dialogue avec les serveurs en mode dépannage (SSH.NET, FluentFTP sans arguments ni message d'accueil, WebDAV : méthode, code, durée). `Services/BugReportContext.cs` : tableau « Environnement ». Côté appli : `Views/AppLogWindow.cs` (≡ → Aide → Journal de fonctionnement : cases par partie, détail technique, erreurs seulement, période, mode dépannage, « Signaler un bug… »). |
| `Localization/L.cs`, `Localization/TranslationWorkbook.cs` | Langues : un fichier par langue (`en.json`, `nl.json`…) intégré au programme, proposé dans les Options avec sa part traduite ; texte manquant en anglais ; traductions abîmées (repères `{0}` différents) écartées ; traductions en essai dans le dossier `traductions` à côté des réglages. Classeur Excel des traducteurs (`.xlsx` écrit et relu sans bibliothèque : français, anglais, traduction). Côté appli : `OptionsViewModel.Translation.cs`. |
| `Operations/FileClipboard.cs` | Couper / Copier / Coller des fichiers : « couper » de Windows (`Preferred DropEffect`), collage dans le même dossier refusé, fichiers venus d'un autre programme. |
| `Operations/ClipboardStaging.cs` | Copies sur le PC (dossier temporaire `TwinPanel\presse-papiers`) des éléments d'un serveur ou d'une archive, pour les donner aux autres programmes par Copier / Coller ou glisser-déposer : un dossier par Copier / glisser, sous-dossiers pour les noms en double (vue à plat), question au-delà de 500 Mo, ménage au Copier suivant et au démarrage (plus d'un jour). Dans l'application : `MainWindowViewModel.Clipboard.cs` (copie au Copier ; `DragStaging` : fichiers vides annoncés au départ du glisser, remplis seulement quand l'autre programme les demande) et `PanelView.AddLazyFilesAsync`. |
| `Operations/RenameMedia.cs` | Valeurs des balises médias de Ctrl+M ([Titre], [Résolution]…), nettoyées pour un nom de fichier valable. |
| `Remote/RemoteDuplicates.cs` | Doublons sur un serveur : tailles, puis `sha256sum` du serveur ou lecture par le réseau après accord (`ServerHashResult` dans `RemoteFileSystem.cs`). |
| `Remote/TransferQueueStore.cs` | Transferts gardés d'une session à l'autre (`SavedTransfer`, `transfers.json`, sans secret), enregistrés régulièrement ; réservés à la première fenêtre ouverte. |
| `Remote/TransferResume.cs` | Reprise des transferts : plan fichier par fichier (`TransferPlan`), tentatives après une coupure (`TransferResume`), coupure ou refus (`ConnectionFailure`), comparaison de la fin déjà transférée (`ResumeTailStream`). |
| `Media/ThumbnailRules.cs` | Miniatures : quels fichiers y ont droit, clé de vignette, mémoire limitée en octets (`ThumbnailCache`). |
| `Compare/` | Comparaison et synchronisation de dossiers (côtés PC ou serveur : `SyncSides.cs`, sens réglable), différences de texte, sommes de contrôle (`HashingStream` : empreinte pendant un téléchargement). |
| `Viewer/` | Détection d'encodage, affichage hexadécimal, `TextDocument` (éditeur : encodage et fins de ligne conservés). |
| `Tools/ExternalTools.cs` | Éditeurs et visionneuses externes : détection (sous Linux : VSCodium, Kate, gedit, Mousepad, GNOME Text Editor), arguments `%1 %L %N %D`, éditeur intégré. |
| `Settings/TabTransfer.cs` | Onglets ouverts emportés par une sauvegarde ou une synchronisation : serveurs retrouvés par identifiant ou par adresse, dossiers du PC gardés seulement sur le même système. Contenu au choix : `TransferParts` (`Settings/ConfigSync.cs`). |
| `Customization/DesktopTerminal.cs` | Terminal du bureau sous Linux : programme trouvé et options pour le dossier et la commande. |
| `Customization/DriveBarOrder.cs` | Ordre des lecteurs réseau et des connexions dans la barre des lecteurs, choisi en les glissant (chaque groupe à part). |
| `Tools/LinuxShare.cs` | Partager sous Linux : courriel (`xdg-email`), appareils KDE Connect (`kdeconnect-cli`). |
| `Terminal/` | Terminal intégré. `VtParser` (découpe du flux), `TerminalEmulator` (écran, historique, couleurs, second écran), `TerminalKeys` (clavier, souris, collage), `TerminalSession` (écran + connexion), `TerminalBacklog` (lecture limitée d'un serveur trop rapide), `TerminalCommands` (commandes enregistrées), `TerminalTabRules` (nom et épingle des onglets), `TerminalCommandsWidth` (largeur du panneau des commandes), `TerminalCommandSecrets` (texte des commandes secrètes, dans le coffre), `ConPtyConnection` (programme du PC), `TerminalShells` (programmes installés). Serveurs : `Remote/SshTerminalConnection.cs`. |
| `Settings/` | Réglages enregistrés en JSON. |
| `Media/` | Infos médias (`MediaInfoLib`, `MediaReport`, `MediaCache`), photos (`PhotoInfo`), tags (`AudioTags`), outils externes (`MediaTools`, `MkvEdit`, `ExifEdit`). |
| `Rights/` | Fenêtre Propriétés. `UnixRights.cs` : droits Unix (octal ↔ « rwxr-xr-x », setuid / setgid / sticky), changements partiels (cases changées seulement), utilisateurs et groupes (passwd / group), `RightsApplier` (application récursive, fichiers / dossiers séparés, erreurs listées, taille des dossiers), commandes shell sûres (chmod, chown par numéros). `LocalUnixRights.cs` : disque local sous Linux. `WindowsSecurity.cs` : NTFS (propriétaire, héritage, autorisations), attributs, parcours d'un dossier sans suivre les jonctions. |
| `Remote/` | Lot 6. `ConnectionProfile` (fiche), `ConnectionStore` (liste, import, export), `SecretVault` (coffre chiffré, code de secours, remise à zéro), `RecoveryCodes` (codes de secours), `KnownHosts` (serveurs connus), `SshKeys` (clés), `ConnectionImport` (OpenSSH, FileZilla, Total Commander, WinSCP, PuTTY), `Credentials`, `SshFileSystems` (SFTP, SCP), `FtpFileSystem`, `WebDavFileSystem`, `RemoteSessions` (connexions ouvertes, source des panneaux), `RemoteTransfer` (copies, déplacements, suppressions), `RemoteArchives` (archives créées / extraites / testées depuis ou vers un serveur), `RemoteChecksums` (sommes sur un serveur), `RemoteSyncSide` (serveur comme côté de synchronisation). |

### `src/TwinPanel.App` — l'interface (Avalonia)

| Dossier | Rôle |
|---|---|
| `Views/` | Fenêtres : principale, panneau, visionneuse, éditeur, recherche, synchronisation, comparaison, renommage multiple, gestionnaire de connexions, guide (`HelpWindow`), terminal (`TerminalView`, dessin et saisie). `TExtension.cs` : `{l:T '…'}`, texte traduit dans les fichiers axaml. `TrimmedTextTips.cs` : infobulle du texte entier sur tout texte coupé par « … ». `FileClipboardHost.cs` : presse-papiers du système pour Couper / Copier / Coller (commandes dans `MainWindowViewModel.Clipboard.cs`). |
| `ViewModels/` | État et commandes de chaque écran (onglets, marquage, opérations en cours…). |
| `Services/` | Boîtes de dialogue, file des opérations, lancement des programmes externes, questions de connexion (clé du serveur, certificat, mots de passe), `VaultActions.cs` (mot de passe maître : changer, code de secours, oubli), renvoi des fichiers distants édités. `WindowsShare.cs` : fenêtre de partage de Windows (appels directs, identifiants relevés dans les `.winmd` officiels). |
| `Converters/` | Icônes et couleurs selon le type de fichier. |

### `tests/TwinPanel.Core.Tests` — tests automatiques de la logique (xUnit).

## Paquets Linux

`build-linux.sh` fabrique, selon les outils présents : le `.deb` (Debian, Ubuntu ; `dpkg-deb`), le `.rpm` (Fedora ; `rpmbuild`, paquet `rpm-build`) et l'AppImage (`appimagetool`). Le `.rpm` demande `openssl3-libs` : Fedora 45 n'a plus que OpenSSL 4, que .NET 10 ne sait pas charger.
