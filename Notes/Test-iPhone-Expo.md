# Tester ARPets sur iPhone depuis Windows

Expo Build peut compiler l’export Unity sur un Mac distant. Le profil `iphone-unsigned` produit un IPA sans signature. AltStore Classic permet ensuite de signer et d’installer cet IPA avec un compte Apple personnel. Les apps installées avec un compte gratuit doivent être renouvelées avant leur expiration, au bout de sept jours.

## Compiler une nouvelle version avec Expo

Le dossier `Builds/Expo-iOS` contient le profil de compilation. Dans Unity, avec le module iOS Build Support, exporte le projet Xcode vers `Builds/Expo-iOS/ios`. Le fichier `Unity-iPhone.xcodeproj` doit se trouver dans ce dossier.

En PowerShell, depuis le dossier Unity, exécute les commandes suivantes. Lors de la première configuration, connecte-toi à Expo et associe le dossier à ton projet.

```powershell
Set-Location .\Builds\Expo-iOS
if (-not (Test-Path -LiteralPath 'app.json')) {
    Copy-Item -LiteralPath 'app.example.json' -Destination 'app.json'
}
$env:EAS_NO_VCS = '1'
$env:EAS_PROJECT_ROOT = (Get-Location).Path
npx --yes eas-cli@28.2.0 login --browser
npx --yes eas-cli@28.2.0 init
npx --yes eas-cli@28.2.0 build --platform ios --profile iphone-unsigned
```

Télécharge `ARPets-unsigned.ipa` dans **Fichiers** sur l’iPhone pour le sélectionner depuis AltStore.

## Installer et essayer la démo

1. Installe AltStore Classic depuis ton PC Windows en suivant le [guide officiel AltStore](https://faq.altstore.io/altstore-classic/how-to-install-altstore-windows).
2. Active le mode développeur sur l’iPhone, puis utilise **My Apps → +** dans AltStore pour sélectionner l’IPA. La connexion au compte Apple a lieu sur ton appareil.
3. Ouvre **ARPets**, autorise la caméra, place un chien, puis teste **Parler → Ramène la balle** après avoir accordé l’accès au micro et à la reconnaissance vocale.

[Documentation des builds personnalisés Expo](https://docs.expo.dev/custom-builds/get-started/)
