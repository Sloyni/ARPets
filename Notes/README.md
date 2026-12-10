# ARPets

Première démo de chien en réalité augmentée avec Unity 6.6.12f1, AR Foundation 6.6.2, ARCore et ARKit. Le catalogue utilise les modèles et les animations du pack fourni et propose 14 races et 17 apparences.

## Lancer la démo dans Unity

Ouvrez le dossier `ARPets` dans Unity Hub avec la version **6000.6.12f1**. Dans Unity, choisissez **ARPets → Ouvrir la démo**, puis **Play**. La pièce simulée apparaît automatiquement dans l’éditeur et dans le lecteur Windows.

- Choisissez la race avec **‹** et **›**. Quand plusieurs robes sont disponibles, cliquez sur leur nom pour les faire défiler.
- Cliquez au sol ou sur **Placer le chien**. Le bouton **Style** permet de modifier l’apparence du chien déjà placé.
- Laissez le chien à distance environ neuf secondes. Approchez-vous à moins de 1,6 m pour le réveiller. Il vient jusqu’à environ 85 cm.
- Utilisez **Simuler la voix** pour injecter « Ramène la balle », ou **Lancer la balle** pour déclencher directement le jeu.
- Ouvrez **⋯** ou appuyez sur **F1** pour afficher l’état, le nombre de plans, la distance et les images par seconde. Le panneau propose **Dormir**, **Approcher**, **Reculer** et **Replacer le chien** en simulation.

### Raccourcis de simulation

| Action | Touche |
|---|---|
| Se déplacer | ZQSD ou WASD |
| Orienter la caméra | Flèches |
| Placer au viseur | Espace |
| Lancer la balle | B |
| Déclencher le repos | N |
| Replacer | R |
| Afficher les diagnostics | F1 |

**ARPets → Tester la simulation** exécute la vérification automatique. Suivez les lignes `[ARPets QA]` dans la console. Le menu **Recréer les ressources de la démo** reconstruit les préfabs, les contrôleurs et la scène à partir du pack.

## Utiliser un téléphone

Sur Android, utilisez un appareil compatible ARCore sous Android 8.0 ou version ultérieure. Sur iOS, utilisez un appareil compatible ARKit sous iOS 16 ou version ultérieure.

1. Autorisez la caméra, puis balayez lentement le sol avec le téléphone. Quand le viseur devient vert, choisissez une race et touchez le sol ou **Placer le chien**.
2. Approchez-vous du chien s’il dort. Le comportement dépend de la position horizontale du téléphone.
3. Appuyez sur **Parler**, autorisez le micro et dites « Ramène la balle ». Sur iOS, autorisez aussi la reconnaissance vocale. Le service vocal du téléphone peut avoir besoin d’Internet. **Lancer la balle** reste disponible.
4. Visez une zone dégagée au sol. La démo choisit un point de chute sur une surface horizontale détectée. Les déplacements du chien suivent un trajet direct sur le sol.

### Builds

Dans **File → Build Profiles**, sélectionnez **Android** ou **iOS**. Configurez le support de la plateforme via Unity Hub. Le build Android de développement est un APK ARM64. Le build iOS produit un projet Xcode à ouvrir sur un Mac pour signer et installer l’application.

Les méthodes Unity batch `ARPets.Editor.DemoBuild.Android`, `ARPets.Editor.DemoBuild.iOS` et `ARPets.Editor.DemoBuild.Windows` produisent leurs fichiers dans `Builds/`. Utilisez `-buildTarget Android`, `-buildTarget iOS` ou `-buildTarget Win64` avec la méthode correspondante.

Pour suivre les diagnostics sur un Android connecté, lancez `adb logcat -s Unity` et cherchez `[ARPets]`. Sur iOS, les mêmes événements apparaissent dans la console Xcode pendant le lancement sur l’iPhone.

## Unity MCP

Le package **MCP for Unity 10.3.0** est déclaré dans le projet. Cette machine utilise le serveur HTTP local `http://127.0.0.1:8091/mcp` et l’entrée Codex `arpetsUnity`. Le menu **ARPets → Configurer Unity MCP (local)** enregistre les préférences de démarrage du pont pour l’éditeur. Dans **Window → MCP for Unity**, vérifiez l’état de la connexion et redémarrez l’éditeur si vous venez de modifier la configuration.
