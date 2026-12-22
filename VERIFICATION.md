# Vérification NOX Hub 2.1.3
- Compilation : OK, .NET SDK 8.0.422, Release, RID win-x64, autonome.
- Tests hors matériel : modèles Hue, Sensibo, Ookla ; voir tests/ et sorties de vérification.
- XAML : analyse XML et liaisons événementielles, compilation WPF réussie.
- Hue : API locale v1 HTTPS, confiance au premier usage explicite sur IP privée, empreinte SHA-256 épinglée, pas de redirections sur la connexion locale, données de connexion protégées par DPAPI utilisateur. Reconnexion nécessaire si le certificat/IP change.
- Les changements V2.0.1 pour Climate Control et la température CPU sont conservés. Le capteur CPU fonctionne sur la machine du product owner lors du lancement administrateur, selon son retour.
- Pas de test réel du Bridge ni du rendu WPF dans l’environnement Linux de compilation.

- Installateur NSIS 3.11 par utilisateur, compilation locale. Ce programme et le rendu WPF restent à tester sur Windows.

- Dégradé partagé asservi au défilement (sans animation continue) et titre simplifié : compilation WPF ; le rendu et la fluidité restent à vérifier sur la machine Windows de test.

- Régression de démarrage signalée en 2.1.2, cause exacte inconnue faute de journal Windows. Base 2.1.0 restaurée, décor isolé et appliqué après le chargement, erreur de démarrage affichée et journalisée localement. Pas de test WPF natif dans Linux.
