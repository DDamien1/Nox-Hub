# NOX Hub 2.1.3
Application de bureau Windows 11 / x64. Cinq modules personnalisables : Climate Control (violet), Philips Hue (rose/violet), Spotify (magenta), System (cyan) et Speedtest (cyan/magenta). Discord retiré.

## Installateur Windows
Le programme d’installation NSIS par utilisateur inclut le runtime .NET, crée les raccourcis et conserve les préférences et connexions existantes. Pour le reconstruire depuis les sources, installer le SDK .NET 8 et NSIS 3, puis lancer installer/Build-Installer.ps1 dans PowerShell. Le fichier Setup .exe n’est pas versionné.

## Démarrage manuel
1. Fermer la version précédente de NOX Hub, conserver son dossier en sauvegarde.
2. Cloner le dépôt ou télécharger son archive source dans un dossier stable.
3. Depuis le dépôt source, installer le SDK .NET 8 puis lancer Construire-NOX-Hub.cmd. Une fois la compilation réussie, lancer Lancer-NOX-Hub.cmd. Le runtime est inclus dans la compilation autonome.
4. Si le démarrage automatique était actif dans la V1, décocher puis recocher cette option dans les paramètres de la V2 pour pointer vers le nouvel exécutable.
5. Version de développement non signée Authenticode. Ne pas désactiver la sécurité Windows.

## Modules indépendants
Ouvrir ⚙ puis MODULES AFFICHÉS et cocher/décocher chaque module. La carte disparaît et son polling régulier s'arrête. Les paramètres sont sauvegardés automatiquement. Un module désactivé peut être réactivé à tout moment. Le module Hue est activé par défaut ; les choix existants des autres modules sont conservés.

## Climate Control · Sensibo
1. Ouvrir les paramètres NOX Hub et cliquer « Importer Climate Control existant ». Si Climate Control Windows 2.4 est configuré, la V2 lit uniquement la clé DPAPI du profil local et le dernier appareil dans ses réglages d'origine (%LOCALAPPDATA%/ClimateControl). Elle ne modifie aucun fichier de l'application autonome.
2. Si l'import ne marche pas, générer une clé personnelle sur https://home.sensibo.com/me/api et la saisir dans le champ masqué. Ne pas la partager.
3. Activer « Mémoriser la clé chiffrée » pour permettre la reconnexion automatique de NOX Hub. L'original de Climate Control n'est pas touché. Déconnecter dans NOX Hub efface uniquement sa copie locale chiffrée.
4. Choisir le climatiseur si plusieurs appareils sont présents. Les commandes et la température suivent les capacités renvoyées par Sensibo : marche/arrêt, mode, consigne +/−, ventilation, oscillation, température ambiante, humidité et état de connexion. L'état est actualisé toutes les 30 s ; avant/après chaque commande il est relu. Si une commande échoue, elle n'est pas prétendue réussie.
5. Les capacités et la disponibilité dépendent du modèle configuré. Les profils, le minuteur, l'historique et le plugin Stream Deck restent dans Climate Control autonome. Vous pouvez le conserver ; NOX Hub ne le désinstalle pas.
6. Le bouton × de NOX Hub ferme uniquement le widget, pas le climatiseur.

## Philips Hue
- Nécessite un Bridge Hue compatible avec l’API locale HTTPS (API REST v1), sur le même réseau IPv4 privé que le PC. Pas de pilotage Bluetooth direct, de contrôle hors domicile ou de synchronisation divertissement. Un Bridge à la fois.
- Cliquer « Détecter » (service officiel discovery.meethue.com, à la demande), ou copier l’adresse IP depuis l’application Hue. Si plusieurs Bridges sont détectés, saisir celle du Bridge souhaité.
- Cliquer « Associer ». Vérifier l’IP affichée avant d’accepter le certificat local ; appuyer sur le bouton physique du Bridge, puis confirmer. L’empreinte SHA-256 est mémorisée : aucune clé n’est envoyée avant l’approbation du certificat, les requêtes suivantes vérifient strictement l’empreinte ; si le certificat change, une nouvelle association est nécessaire. Première connexion de type confiance au premier usage, à effectuer sur son propre réseau de confiance.
- Sélectionner une pièce/zone ou une lampe. Marche/arrêt, luminosité ±10 points environ, quatre couleurs et deux blancs si le matériel annonce ces capacités. Pour les pièces, l’état allumé indique qu’au moins une lampe est allumée et la luminosité est l’état d’action du groupe, pas la moyenne. Les couleurs prédéfinies allument l’éclairage. Les commandes de groupe affectent les lampes de la pièce/zone.
- Actualisation toutes les 10 secondes lorsque le module est actif, et après les commandes. Les erreurs sont affichées ; pas d’animation rapide.
- La clé d’association, l’IP et l’empreinte sont conservées dans %LOCALAPPDATA%/NoxHub/hue-bridge.bin sous DPAPI CurrentUser. « Oublier la connexion locale » efface uniquement cette copie ; la révocation côté Bridge reste à faire dans Hue si souhaitée.
- API officielle : https://developers.meethue.com/ ; avant distribution publique, vérifier les conditions du programme développeur et enregistrer l’application si nécessaire.
- La compilation Windows est vérifiée ; la compatibilité effective Bridge/firmware et le rendu WPF restent à tester sur un vrai PC avec Hue.

## Spotify
Ouvrir Spotify sur Windows et lancer un morceau. Le mode local détecte le lecteur Spotify natif et ses commandes disponibles. Un navigateur peut ne pas être identifié comme Spotify.
Pour Spotify Connect entre appareils, créer une application personnelle sur https://developer.spotify.com/dashboard, ajouter exactement http://127.0.0.1:48731/callback aux Redirect URIs, saisir le Client ID dans NOX, puis autoriser dans le navigateur. Les jetons restent en mémoire, le Client ID est sauvegardé. Le mode distant dépend de vos droits, abonnement et quotas. Aucune clé secrète requise.

## System
Jauges CPU et GPU en demi-cercle, échelle fixe 0–110 °C ; le chiffre au centre est la mesure réelle, le pourcentage de charge est distinct. Source de température CPU indiquée. Les lectures 0 °C, non finies ou manifestement invalides sont exclues et une autre source CPU plausible est recherchée. Une mesure de carte mère explicitement nommée CPU peut servir de dernier recours et est identifiée comme telle. Si rien n'est accessible, « — °C » s'affiche. Si nécessaire, relancer NOX Hub en administrateur après consentement UAC. Ce mode a permis de lire le capteur du PC de test, sans garantir la compatibilité avec tous les PC.
Si le CPU ne remonte pas, utiliser la relance administrateur proposée par le module Système. Conserver Windows Defender et les protections du noyau actifs. Le pilote PawnIO éventuellement nécessaire est indépendant, non fourni et non installé par NOX.

## Speedtest · Ookla
- Le module lance le CLI officiel Ookla installé séparément. Il ne contient pas le logiciel propriétaire Ookla, n'utilise pas ses identifiants, et ne déclenche aucun test automatique.
- Télécharger le CLI Windows sur https://www.speedtest.net/apps/cli et extraire l'archive dans un dossier stable. Lancer speedtest.exe dans un terminal une première fois pour consulter et accepter personnellement ses conditions si souhaité. Le CLI est destiné à un usage personnel non commercial selon ses conditions ; vérifier les droits applicables avant une diffusion ou utilisation commerciale.
- Dans NOX, cliquer « Choisir le CLI » et sélectionner ce speedtest.exe officiel. Puis « Lancer le speedtest ».
- Débit descendant/montant en Mbit/s, ping/gigue en ms. La précision dépend du réseau, du serveur choisi par Ookla et du trafic en cours. Aucun score n'est simulé. Le test peut consommer beaucoup de données ; bouton Annuler disponible.
- Si l'on ne souhaite pas installer le CLI, le bouton « Site Ookla » ouvre la page officielle ; le test intégré n'est pas utilisable sans CLI.

## Vie privée et diffusion
Aucun serveur NOX, aucune télémétrie NOX. Les communications sont dirigées vers les services choisis ; Ookla communique avec ses propres serveurs lorsque le test est lancé. Les secrets Sensibo restent protégés par DPAPI CurrentUser ; le code source et les licences des dépendances sont joints. NOX Hub n'a pas encore de licence de publication choisie. Ce dépôt rend le code consultable ; aucune licence de réutilisation de NOX Hub n’a été sélectionnée. Les composants tiers restent soumis à leurs propres licences.

## Correctif 2.0.1
- Menus Climate Control : affichage explicite du nom de l'appareil et des choix français, sans chaîne de type C# ni propriétés internes.
- Si la température CPU est indisponible en session standard, le module propose une relance volontaire avec confirmation UAC. Ce n'est pas le lancement par défaut et n'est pas mémorisé. Le diagnostic indique maintenant la version de LibreHardwareMonitor et si l'entrée de service PawnIO est repérée (sans prétendre que le pilote fonctionne).
- L'exécution avec des privilèges administrateur ne garantit pas de récupérer un capteur absent. Si la température demeure indisponible, partager le diagnostic et ne pas désactiver les protections Windows.

## Correctif 2.1.1
- Barre de défilement fine et arrondie, dégradé violet/cyan et effet néon au survol.
- Suppression du bouton diagnostic CPU dans le module Système ; relance administrateur conservée.

## Correctif 2.1.2
- Dégradé néon dynamique rose/violet/cyan, partagé par le contour, le logo, la barre sous le titre et la barre de défilement. Les teintes suivent la position de défilement verticale de NOX Hub dans les deux sens. Elles restent fixes à l'arrêt ; aucune animation de fond ni minuterie dédiée.
- En-tête allégé : NOX HUB seul.

## Correctif 2.1.3
- Retour à la base d’interface 2.1.0, titre simplifié et bouton diagnostic retiré.
- Dégradé lié au scroll appliqué après affichage de la fenêtre, sans ressource WPF partagée mutable. Si la personnalisation de la barre échoue, elle reste au style Windows et le widget continue.
- En cas d’erreur au démarrage, affichage du message et journal local %LOCALAPPDATA%/NoxHub/startup-error.txt, sans envoi externe.
- Le lancement réel sur Windows reste à confirmer.
