[简体中文](../README.md) · [English](README.en.md) · [Русский](README.ru.md) · [Español](README.es.md) · [Português](README.pt-PT.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · [日本語](README.ja.md) · [한국어](README.ko.md) · [繁體中文](README.zh-TW.md)

# FeiTou 1.3.1 · AirDrop pour Windows

Échangez des fichiers, des photos, des vidéos et du texte entre un PC et un iPhone. Sur le téléphone, choisissez **Partager → AirDrop**. Aucun code QR à scanner, aucun site à ouvrir et aucune application à installer sur l’iPhone.

> [!WARNING]
> Ce client tiers est expérimental. Sa validation sur un iPhone réel reste à faire. Il nécessite **Windows 11 x64** et une carte Wi-Fi PCI compatible d’Intel, de Realtek ou de MediaTek. Activer AirDrop change temporairement le pilote. **Le Wi-Fi, Clash Party, le Bureau à distance et les téléchargements peuvent être interrompus.** Lisez la [notice d’installation](../installer/Notice.fr.txt) avant de continuer.

<p align="center">
  <img src="idle.fr.png" width="45%" alt="FeiTou en veille" />
  <img src="invite.fr.png" width="45%" alt="Confirmation de réception de deux vidéos" />
</p>

<p align="center"><sub>Aperçu hors ligne avec un appareil et une demande simulés</sub></p>

## Changer de langue

Ouvrez le menu du globe en haut à droite et choisissez l’une des dix langues. Le changement est immédiat. FeiTou mémorise votre choix pour votre compte Windows. Au premier lancement, il utilise la langue d’affichage de Windows ou l’anglais si cette langue est indisponible. Le programme d’installation propose son propre choix de langue. Le nom du PC affiché sur l’iPhone reste identique.

## Vérification de compatibilité intégrée et mise à jour

Le programme d’installation vérifie automatiquement ce PC sans installer de pilote ni modifier la connexion Wi-Fi pendant le contrôle. Sélectionnez **Copier les résultats** ou **Revérifier**. Après l’installation, sélectionnez **Vérifier** dans la fenêtre principale de FeiTou. Aucun outil supplémentaire n’est nécessaire.

Pour mettre à jour FeiTou, terminez la session, puis cliquez sur **Quitter FeiTou** en bas à droite de l’ancienne fenêtre. Fermer la fenêtre laisse FeiTou actif dans la zone de notification. Désinstallez l’ancienne version dans les paramètres de Windows, puis lancez le programme d’installation complet de la nouvelle version.

## De l’iPhone vers le PC

1. Activez le Wi-Fi et le Bluetooth sur les deux appareils. Désactivez le partage de connexion. Dans FeiTou, cliquez sur **Activer AirDrop** et attendez l’état **Prêt à recevoir**.
2. Dans Photos ou Fichiers, touchez **Partager → AirDrop**, puis sélectionnez le nom du PC indiqué dans FeiTou.
3. Vérifiez l’expéditeur et le nombre de fichiers. Cliquez sur **Accepter et enregistrer**. Les fichiers sont enregistrés dans `%USERPROFILE%\Downloads\飞投接收`.

## Du PC vers l’iPhone

1. Sur l’iPhone, réglez AirDrop sur **Tout le monde pendant 10 minutes** et gardez l’écran allumé. Sur le PC, cliquez sur **Activer AirDrop**. Vous pouvez lancer la recherche avant de choisir les fichiers.
2. La section **Appareils destinataires** reste visible sous **Envoyer à l’iPhone**. **Cliquez sur le nom de votre iPhone**, même si la liste ne comporte qu’un appareil. S’il n’apparaît pas, cliquez sur **Actualiser**.
3. Déposez les fichiers dans FeiTou ou collez du texte ou un lien. Cliquez sur **Envoyer**, puis acceptez le transfert sur l’iPhone. Le texte brut est transmis dans un fichier UTF-8.

Sélectionnez plusieurs fichiers avec **Ajouter des fichiers** ou déposez-les en une ou plusieurs fois. La liste affiche le total. Cliquez sur **×** pour retirer un élément ou sur **Vider la liste** pour tout retirer. Les originaux restent intacts.

FeiTou ne prend pas en charge l’authentification par compte Apple, le mode « Contacts uniquement » ni les codes AirDrop. Consultez le [guide d’Apple](https://support.apple.com/119857) pour les réglages de l’iPhone.

## Si l’iPhone reste en attente

Annulez la demande en attente sur l’iPhone, puis cliquez sur **Actualiser** dans FeiTou. Seul le moteur de transfert de l’application redémarre. FeiTou ne change pas le mode de la carte Wi-Fi. Attendez que **Prêt à recevoir** s’affiche avant de sélectionner à nouveau le PC sur l’iPhone.

| État dans FeiTou | Marche à suivre |
| --- | --- |
| Prêt à recevoir | Le PC n’a pas encore reçu de connexion. Rapprochez les appareils et vérifiez le Bluetooth sur les deux. |
| En attente des fichiers | L’iPhone est connecté, mais la demande n’est pas arrivée. Laissez-lui le temps de préparer les vidéos. |
| Demande reçue | Confirmez la réception sur le PC. Refusez toute demande dont l’expéditeur ou les fichiers vous semblent inattendus. |
| En attente du transfert | La demande a été acceptée, mais aucune donnée n’est arrivée. Gardez l’écran allumé, vérifiez que l’original s’ouvre sur le téléphone et essayez une seule photo. |

Si le problème persiste, choisissez **Mode compatible** pour utiliser le canal fixe 6. Cliquez sur **Réessayer en mode auto** pour rétablir la sélection automatique du canal. **Le changement de mode interrompt la connexion sans fil.**

Un transfert interrompu ne peut pas reprendre dans une autre session. Avant de réessayer par petits lots, vérifiez les fichiers déjà enregistrés. Conservez les originaux jusqu’à la vérification des copies.

## Installation et rétablissement du Wi-Fi

- Des droits d’administration sont nécessaires. Le programme d’installation détecte automatiquement les cartes Wi-Fi à partir de 35 identifiants PCI. La compatibilité dépend aussi du pilote, du micrologiciel et, pour certains modèles, de l’identifiant du sous-système. L’installation s’arrête si aucune carte ne correspond ou si plusieurs cartes sont candidates. Les adaptateurs Wi-Fi USB ne sont pas pris en charge.
- Le programme d’installation crée un certificat de signature de code et ajoute le certificat public aux magasins locaux des autorités de certification racines de confiance et des éditeurs approuvés. Il supprime la clé privée après la signature. Il ajoute également le pilote proxy WinAWDL, un service système à démarrage automatique et deux règles de pare-feu entrantes limitées au processus de réception et aux adresses IPv6 locales au lien.
- En veille, Windows contrôle la carte et l’iPhone ne détecte pas le PC. Fermer la fenêtre laisse FeiTou dans la zone de notification. L’application tente de rendre le contrôle à Windows environ 5 secondes après le transfert ou après 4 minutes d’inactivité. Pour agir plus tôt, cliquez sur **Arrêter et rétablir le Wi-Fi**.
- Si le Wi-Fi ne revient pas, quittez FeiTou et lancez **FeiTou · Rétablissement du Wi-Fi en urgence** depuis le menu Démarrer. Cette action désactive le service. Pour désinstaller FeiTou, ouvrez « Applications installées » dans les paramètres de Windows.

## Développement et tests

[Compilation et tests](../BUILD.md) · [Composants et sources](../THIRD_PARTY.md) · [Licence](../LICENSE)

Le client utilise C# et WPF, le service sans fil utilise Rust et le composant Intel utilise C++. Les tests en boucle locale IPv6 ont vérifié les empreintes SHA-256 de 17 vidéos simulées, l’envoi d’un texte chinois en sens inverse et le refus d’une demande. Ils ne couvrent pas les conditions radio réelles, le changement de pilote, la conversion vidéo ou le rétablissement du réseau.

FeiTou utilise [nekodrop](https://github.com/zheznanohana/nekodrop) et d’autres composants libres. Le client et les modifications locales sont distribués sous GPL-2.0-only. Les composants tiers conservent leurs licences. FeiTou est indépendant d’Apple et ne bénéficie d’aucune certification de sa part.
