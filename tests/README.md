# Tests hors matériel

Les deux fixtures C# contiennent des assertions exécutées précédemment dans des projets console .NET 8 temporaires.
- ClimateFixture.cs : modèles ClimateDeviceInfo, ClimateChoice et OoklaResult.
- HueFixture.cs : modèles Hue, validation d'adresse, messages d'erreur et succès de l'API.

Les fichiers sont des fixtures avec instructions de niveau supérieur, à compiler dans des projets de test distincts avec les classes modèles correspondantes (extraites des fichiers source). Ils ne sont pas inclus dans le projet WPF et ne requièrent pas d'identifiants ni de matériel. Les tests de bout en bout sur Windows et les services connectés restent distincts.
