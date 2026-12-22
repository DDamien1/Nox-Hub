# Vérification NOX Hub 2.1.0
- Compilation : OK, .NET SDK 8.0.422, Release, RID win-x64, autonome.
- Tests hors matériel : modèles Hue, Sensibo, Ookla ; voir tests/ et sorties de vérification.
- XAML : analyse XML et liaisons événementielles, compilation WPF réussie.
- Hue : API locale v1 HTTPS, confiance au premier usage explicite sur IP privée, empreinte SHA-256 épinglée, pas de redirections sur la connexion locale, données de connexion protégées par DPAPI utilisateur. Reconnexion nécessaire si le certificat/IP change.
- Les changements V2.0.1 pour Climate Control et la température CPU sont conservés. Le capteur CPU fonctionne sur le PC de test lors du lancement administrateur, selon le retour utilisateur.
- Pas de test réel du Bridge ni du rendu WPF dans l’environnement Linux de compilation.
