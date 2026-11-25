# Multijoueur : troisième joueur et foyers partagés

Branche de travail : `third-player`.

## Objectif

Permettre jusqu'à trois joueurs dans une même ville, en LAN et en ligne, avec la possibilité de jouer à plusieurs dans un même foyer. La simulation d'un terrain doit rester unique : les joueurs présents sur ce même terrain partagent son état en direct. Un PNJ ne peut pas être présent simultanément sur deux terrains différents.

## Règles demandées

- La ville accueille un hôte et jusqu'à deux invités.
- Si un joueur choisit une maison dont le foyer est déjà joué, le joueur qui l'occupe reçoit : « [pseudo] souhaite rejoindre votre foyer. Oui / Non ». Un refus laisse le demandeur à l'extérieur.
- Après acceptation, le joueur peut prendre le contrôle d'un Sim libre de ce foyer. Un Sim déjà contrôlé par un autre joueur ne peut pas être pris.
- Le changement de Sim libère le Sim précédent seulement lorsque le nouveau contrôle a été accepté par la simulation. Deux demandes simultanées pour le même Sim ne doivent pas toutes deux réussir.
- Avec deux joueurs et seulement deux Sims, les joueurs ne peuvent pas échanger directement leurs Sims. Avec un troisième Sim libre, il peut servir d'intermédiaire : A prend le Sim libre, B prend l'ancien Sim de A, puis A prend l'ancien Sim de B.
- Les joueurs présents sur un même terrain partagent la même simulation et le même foyer ; cette situation ne doit pas être traitée comme deux terrains occupés par les mêmes PNJ.

## État de l'implémentation

La première version fonctionnelle est implémentée. Le protocole `simios-city-6` accepte un hôte et deux invités. L'hôte conserve une connexion par invité et diffuse la liste des participants, leurs identifiants, leurs adresses, leur terrain et leurs Sims réservés. Une déconnexion d'invité ne coupe plus l'autre invité. Un quatrième joueur et une version de protocole différente sont refusés.

Chaque participant reçoit un identifiant de ville stable (`70000`, `70001`, `70002`) et une plage distincte pour les nouveaux foyers. Les terrains écoutent sur les ports `37572`, `37573` ou `37574`, ce qui permet de lancer trois instances sur la même machine. Les visites et invitations sont routées vers le participant qui occupe le terrain au lieu d'utiliser un unique « autre joueur ». La connexion d'un terrain vérifie l'adresse et l'identifiant annoncés par la session de ville.

Lorsqu'un joueur choisit un terrain occupé, il rejoint la simulation déjà hébergée. Le joueur du terrain reçoit la demande Oui/Non. Une demande expire après 30 secondes. Le terrain vérifie qu'un membre du foyer est présent et libre, réserve la place pendant la réponse, puis attribue un Sim libre. Une absence de place, un refus ou une expiration renvoie le demandeur dans le quartier avec une explication.

Le changement de Sim reste décidé par la simulation du terrain : un Sim avec l'identifiant d'un autre joueur est refusé, l'ancien Sim n'est libéré qu'au moment où le nouveau est attribué, et les chemins de sélection automatique évitent les Sims occupés. Les portraits indiquent « Déjà joué ». La caméra ne suit que le changement du joueur local.

Le registre des PNJ agrège maintenant les réservations de tous les participants. Un joueur qui partage déjà la simulation d'un terrain ne publie pas une seconde copie de son état ; l'hôte de ce terrain publie les Sims présents. Les pauses, la météo, les présences, les invitations et les mises à jour de foyer transitent par l'hôte de la ville.

Le projet `SimiOS.Client` et l'application macOS compilent avec ces changements. Les changements locaux préexistants dans `TSOLook.cs` et une partie de `UILotControl.cs` ont été préservés.

Un essai automatisé sur trois instances isolées a validé le chemin principal : l'hôte a accepté `GuestOne` puis `GuestTwo`, avec les identifiants `70001` et `70002`; les terrains ont écouté sur `37572` et `37573`; `GuestTwo` a demandé à rejoindre le terrain 7 hébergé par `GuestOne`; après acceptation, les deux copies ont partagé la même simulation et `GuestTwo` a reçu `Betty` (`PersistID 70002`) tandis que `GuestOne` conservait `Bob` (`PersistID 65537`). Le test a aussi confirmé qu'un invité peut encore rendre visite au terrain de l'hôte et qu'il ne peut pas voler un Sim résident contrôlé par l'hôte.

Le script d'empaquetage macOS reconstruit désormais explicitement `SimiOS.Client` en Release avant de créer le bundle. Sans cette étape, `--no-dependencies` pouvait embarquer une ancienne DLL et masquer les nouveaux identifiants et ports pendant les essais.

## Limites connues

- Les connexions de terrain restent directes entre les machines. En LAN cela fonctionne avec les trois ports. Sur Internet, chaque machine qui héberge un terrain doit être joignable sur son port ; aucun relais de simulation de terrain via l'hôte de la ville n'est encore fourni.
- Une invitation téléphonique est diffusée aux autres participants. L'interface ne propose pas encore de choisir un destinataire précis.
- La variable globale TS1 du Sim sélectionné demeure commune à la simulation déterministe. Les commandes et caméras utilisent l'identifiant local, mais les scripts historiques qui lisent directement cette globale doivent être surveillés pendant les essais à plusieurs dans un foyer.

## Validation à réaliser

- Connexion Internet de trois machines derrière des routeurs différents ; refus d'un quatrième et de versions incompatibles ; refus d'une invitation, déconnexion et reconnexion d'un invité sans couper les autres.
- Trois joueurs sur trois terrains : aucun PNJ ne se retrouve sur deux terrains ; départ et retour d'un joueur libèrent correctement les réservations.
- Trois joueurs sur un même terrain ; demande de foyer refusée, absence de Sim libre, départ pendant une demande et départ de l'hôte du terrain.
- Deux joueurs demandent simultanément le même Sim : un seul réussit, l'autre conserve son Sim. Vérifier l'échange avec trois Sims et l'impossibilité avec deux.
- Vérifier caméra, interactions, argent, temps, pause, invitations et déplacements indépendants de chaque joueur.
- Sauvegarder puis recharger après des changements par chacun des joueurs ; vérifier qu'aucun foyer ni budget n'est écrasé. Répéter avec un joueur qui quitte ou se déconnecte.
- Vérifier la partie solo et une session à deux joueurs existante. Effectuer les essais sur des sauvegardes isolées.
