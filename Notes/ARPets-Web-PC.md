# ARPets dans Safari depuis le PC

Le navigateur de l’iPhone capture les images de la caméra et les envoie en HTTPS au PC. Unity incruste le chien et renvoie l’image composée. Les images restent en mémoire pendant le traitement et passent sur le réseau local.

## Premier accès sur l’iPhone

1. Connecte l’iPhone au Wi-Fi du routeur auquel le PC est relié. Ouvre [la page de configuration](http://192.168.150.52:8765/) dans Safari.
2. Télécharge le profil **ARPets - certificat local** et installe-le dans **Réglages → Général → VPN et gestion de l’appareil**. Dans **Réglages → Général → Informations → Réglages des certificats**, active la confiance pour ce certificat. [Guide Apple](https://support.apple.com/fr-fr/102390)
3. Ouvre [ARPets en HTTPS](https://192.168.150.52:8766/) et saisis le code affiché au démarrage sur le PC.
4. Touche **Ouvrir la caméra**, autorise Safari, vise le sol et touche **Placer le chien**. Change la race ou la robe à tout moment. Essaie **Lancer la balle**. **Parler** apparaît si le navigateur expose la reconnaissance vocale.
5. Les **Commandes de la démo** servent à tester le repos, l’approche, le recul et le repositionnement. **Activer les mouvements** utilise l’orientation du téléphone quand Safari l’autorise.

Le sol et la distance sont simulés, et le gyroscope peut orienter la caméra virtuelle. La démo n’estime pas la translation du téléphone dans la pièce.

## Relancer sur le PC

Le lecteur Unity se lance en même temps que le serveur Node. Depuis le dossier du projet, remplace l’adresse par l’IPv4 du PC si elle a changé et exécute :

```powershell
node WebPC/server.mjs 192.168.150.52
```

La console affiche le code de connexion et les deux liens iPhone. Pour voir le code de la session déjà lancée en arrière-plan :

```powershell
(Get-Content "$env:LOCALAPPDATA/ARPetsWeb/session.json" -Raw | ConvertFrom-Json).pin
```

Sur le PC, ouvre [l’aperçu local](http://127.0.0.1:8765/) et choisis **Pièce virtuelle**. Le rendu accepte un écran actif à la fois. Si le lien iPhone est inaccessible, vérifie que les deux appareils se trouvent sur le même réseau et que Node.js reçoit les connexions entrantes dans le pare-feu.

Le menu Unity **ARPets → Compiler le rendu web Windows** régénère le lecteur dans `Builds/Web-PC`. Les journaux du lecteur et du serveur se trouvent dans `%LOCALAPPDATA%/ARPetsWeb`.
