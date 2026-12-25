# Politique de confidentialité de TwinPanel

*English version: [PRIVACY.md](PRIVACY.md)*

Dernière mise à jour : 25 décembre 2026. Valable pour TwinPanel sous Windows (installé ou portable) et sous Linux.

## En bref

- TwinPanel ne contient ni publicité, ni statistiques d'usage, ni pistage, et ne demande aucun compte TwinPanel.
- L'auteur n'a aucun serveur qui reçoit vos données. Vos fichiers, mots de passe, réglages et journaux ne lui sont jamais envoyés par le programme.
- TwinPanel se connecte seulement à GitHub (mises à jour, nombre de téléchargements) et aux serveurs que vous choisissez vous-même.

## Qui est responsable

TwinPanel est un projet personnel et gratuit de Georges Christophe (chrypox), en Belgique. Contact : **admin@chrypox.be**.

## Ce qui sort de votre ordinateur

### GitHub : mises à jour et nombre de téléchargements

| Quand | Ce qui se passe |
|---|---|
| Au démarrage, une fois par jour au plus, **seulement si vous avez accepté** | TwinPanel lit la liste publique des versions |
| Quand vous cliquez sur « Rechercher une mise à jour » | La même lecture |
| Quand vous acceptez une mise à jour | TwinPanel télécharge les fichiers de la nouvelle version |
| Quand vous ouvrez « À propos » | TwinPanel lit le nombre total de téléchargements |

Ces demandes passent par HTTPS. Elles contiennent le nom « TwinPanel », mais ni identifiant personnel, ni information sur vos fichiers ou vos réglages. Comme pour toute connexion à Internet, GitHub voit votre adresse IP. L'auteur ne la reçoit pas : il voit seulement le nombre total de téléchargements de chaque fichier.

GitHub traite ces données selon sa propre [déclaration de confidentialité](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

### Vos serveurs (SFTP, SCP, FTP, FTPS, WebDAV, terminal SSH)

Quand vous ouvrez une connexion, TwinPanel envoie au serveur choisi ce qui est nécessaire : votre identifiant, votre mot de passe ou la preuve que vous avez la clé (la clé privée elle-même n'est pas envoyée), vos commandes et les fichiers que vous transférez. Tout va à ce serveur, en passant par le serveur de rebond ou le proxy que vous avez éventuellement réglé, jamais par l'auteur. La personne ou l'entreprise qui gère le serveur est responsable de ce qu'elle en fait.

**Attention :** FTP simple et WebDAV en HTTP ne sont pas chiffrés. Votre mot de passe et vos fichiers peuvent y être lus sur le réseau. Préférez SFTP, SCP, FTPS ou WebDAV en HTTPS.

Une synchronisation automatique, si vous en créez une, copie aussi des fichiers vers le serveur ou le dossier choisi, tant que TwinPanel est ouvert.

### « Signaler un bug »

Ce bouton prépare une fiche : version de TwinPanel, système, environnement, réglages modifiés et lignes du journal de fonctionnement. Après votre accord, il la copie dans le presse-papiers et ouvre dans votre navigateur une page GitHub déjà remplie. **Le contenu de cette page est donc transmis à GitHub dès son ouverture**, mais rien n'est publié tant que vous ne cliquez pas sur « Create ». Une fiche publiée est visible par tous : relisez-la avant.

### Ce que vous lancez vous-même

Partager un fichier, ouvrir un lien, ouvrir un fichier dans un autre programme ou lancer une commande transmet des données au programme ou au service choisi, selon ses propres règles. De même, un fichier de synchronisation de la configuration placé dans un dossier en ligne (Nextcloud, OneDrive…) est envoyé par ce service, pas par TwinPanel.

## Ce qui reste sur votre ordinateur

Tout est dans un seul dossier : `%APPDATA%\TwinPanel` sous Windows, `~/.config/TwinPanel` sous Linux, `Data` à côté du programme en version portable. « À propos » montre le dossier utilisé.

| Données | Protection | Durée |
|---|---|---|
| Réglages, onglets, historique des dossiers, profils de synchronisation | Non chiffrés | Jusqu'à ce que vous les effaciez |
| Connexions (adresse, identifiant, notes) et serveurs connus | Non chiffrés, sans mot de passe | Jusqu'à ce que vous les effaciez |
| Mots de passe, clés privées et commandes secrètes enregistrés | Coffre chiffré | Jusqu'à ce que vous les effaciez |
| Journal des opérations (noms et chemins des fichiers, noms des connexions) | Non chiffré | 90 jours |
| Journal de fonctionnement | Conçu pour ne contenir ni chemin, ni nom de fichier ou de serveur, ni identifiant, ni mot de passe | 60 jours, 50 Mo au plus |
| `crash.log` (erreurs imprévues ; un message d'erreur peut citer un chemin) | Non chiffré ; aussi à côté du programme quand c'est possible | Jusqu'à ce que vous l'effaciez |

TwinPanel crée aussi des copies de travail dans le dossier temporaire du système, par exemple pour ouvrir un fichier d'un serveur ou d'une archive. Certaines peuvent y rester après la fermeture ; vous pouvez effacer le dossier `TwinPanel` qui s'y trouve.

### Mots de passe et clés

- Un mot de passe n'est enregistré que si vous le demandez.
- Le coffre est chiffré, et lié à votre compte Windows ou au trousseau de votre bureau Linux. Un mot de passe maître peut s'y ajouter ; il est obligatoire en version portable, ou sous Linux sans trousseau.
- L'auteur ne peut ni lire votre coffre, ni retrouver votre mot de passe maître.
- L'export des connexions et la sauvegarde des réglages ne contiennent aucun mot de passe enregistré dans le coffre. Le fichier de synchronisation peut en contenir, si vous le choisissez : il est entièrement chiffré avec votre phrase secrète.
- Une commande de terminal enregistrée sans la case « Secret » est gardée en clair : n'y mettez pas de mot de passe.

## Vos choix

- **Mises à jour :** la recherche automatique s'active ou s'arrête dans Options → Mises à jour.
- **Mots de passe :** ne pas les enregistrer, ajouter un mot de passe maître, ou vider le coffre.
- **Connexions et profils :** les modifier ou les supprimer à tout moment.
- **Journaux :** fermez TwinPanel, puis supprimez le dossier `journaux`, `operations-journal.jsonl` ou `crash.log`.
- **Tout effacer :** fermez TwinPanel, puis supprimez son dossier de réglages. La désinstallation ne le supprime pas. Sous Linux, supprimez aussi l'entrée de TwinPanel dans votre trousseau. Pensez enfin aux sauvegardes, exports et fichiers de synchronisation que vous avez créés ailleurs.

## Si vous contactez l'auteur

Si vous écrivez par courriel ou sur GitHub, l'auteur reçoit ce que vous envoyez (votre adresse ou votre nom GitHub, et votre message). Il s'en sert seulement pour vous répondre et améliorer TwinPanel, et ne le vend pas. Les messages publics sur GitHub restent en ligne jusqu'à leur suppression ; un courriel est gardé le temps utile à l'échange.

Vous pouvez demander à voir, corriger ou effacer ces données en écrivant à **admin@chrypox.be**. Vous pouvez aussi vous adresser à l'autorité de protection des données de votre pays (en Belgique : [Autorité de protection des données](https://www.autoriteprotectiondonnees.be)).

## Changements

Si TwinPanel change sa façon de traiter des données, cette page sera mise à jour, avec une nouvelle date. Les anciennes versions restent visibles dans l'historique de GitHub.
