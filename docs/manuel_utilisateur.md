# Manuel utilisateur – IP MASTER 2.0

## 1. Démarrage

### 1.1 Lancer le serveur

Sur le poste qui héberge les données :

- Windows : double-clic sur **`run-serveur.bat`** (ou `run.bat`) ;
- Linux / macOS : `./run.sh` ;
- ou en ligne de commande : `dotnet run --project src/IPMaster.Web`.

La console affiche les adresses à utiliser et ouvre `http://localhost:5080`.

### 1.1bis Base de données PostgreSQL

Les données sont enregistrées dans PostgreSQL 18, sur le port **5433** :

| Paramètre | Valeur |
|---|---|
| Base | `ipmaster` |
| Utilisateur | `koda` |
| Mot de passe | `KODA` |

Le serveur crée la base et les tables au premier démarrage. La configuration se trouve
dans `src/IPMaster.Web/appsettings.json` (section `Database`). En cas de besoin, on peut
revenir à SQLite en mettant `"Provider": "Sqlite"` : le fichier
`src/IPMaster.Web/App_Data/ipmaster.db` est conservé.

### 1.2 Se connecter depuis le même PC

Ouvrir <http://localhost:5080> dans un navigateur.

### 1.2bis Application de bureau Windows (WPF)

L'interface de bureau est l'application principale (aucun navigateur nécessaire) :

1. Double-cliquer sur **`run-desktop.bat`** : le serveur démarre, puis la fenêtre
   **IP MASTER – Connexion** s'ouvre.
2. Laisser le serveur `http://localhost:5080` (ou saisir l'IP du serveur).
3. Se connecter avec `kodaxavier0@gmail.com` / `Admin12345`
   (ou `admin@ipmaster.local` / `Admin12345`), puis changer le mot de passe.

L'application affiche : tableau de bord, projets (liste et création), inventaire
(sous-réseaux et équipements), journal de travaux et changement de mot de passe.
Un compte **ADMIN** voit en plus les **comptes utilisateurs** et le **journal d'audit**
(qui a créé quoi, qui a fait quoi, avec la date et l'adresse IP).

### 1.3 Se connecter depuis un autre PC ou un téléphone

1. Les deux postes doivent être sur le **même réseau Wi-Fi / LAN**.
2. Relever l'adresse IPv4 affichée par le serveur (ex. `192.168.1.25`).
3. Depuis l'autre poste :
   - navigateur / téléphone : `http://192.168.1.25:5080` ;
   - client console C# : `run-client.bat 192.168.1.25 9000`.
4. Si nécessaire, autoriser les ports dans le pare-feu Windows (PowerShell administrateur) :

```powershell
New-NetFirewallRule -DisplayName "IP MASTER" -Direction Inbound -LocalPort 5080,9000 -Protocol TCP -Action Allow
```

### 1.4 Page « Connexion mobile »

Menu **Système → Connexion mobile**. Cette page :

- rappelle l'adresse HTTP et l'adresse TCP du serveur courant ;
- permet de saisir une **adresse IP + port** et de **tester la connexion** ;
- ouvre directement l'application d'un autre serveur IP MASTER ;
- partage l'adresse du serveur sur le téléphone ;
- explique les trois modes : PC → PC, téléphone → PC, téléphone ↔ téléphone.

### 1.5 Installer l'application sur téléphone (PWA)

Ouvrir l'URL dans Chrome / Edge / Safari, puis choisir
« Ajouter à l'écran d'accueil » ou « Installer l'application ».
L'interface s'ouvre ensuite comme une application, avec le même serveur.

> Les deux téléphones se connectent au même serveur (le PC qui exécute
> `run-serveur.bat`) : ils partagent ainsi les mêmes données.

### 1.6 Client C# autonome

Pour un autre PC sans SDK .NET, lancer une fois `publier-client.bat`, puis copier
`publish\client-win-x64` sur le second PC et exécuter :

```bat
IPMaster.Client.exe 192.168.1.25 9000
```

## 2. Page « Réseau & clients »

Cette page affiche :

- l'état du serveur **HTTP** (port 5080) et **TCP** (port 9000) ;
- les **adresses LAN** à recopier sur l'autre poste ;
- le nombre de **clients TCP connectés** ;
- un bouton **Tester le serveur TCP** (ouvre une vraie connexion et envoie `PING`) ;
- un **journal réseau** (connexions, commandes, erreurs) ;
- le guide de connexion PC / téléphone et le rappel du pare-feu.

## 3. Client console C# (`IPMaster.Client`)

Lancer `run-client.bat`, puis saisir l'adresse IP et le port du serveur.

Commandes disponibles :

| Touche | Commande | Action |
|---|---|---|
| `1` | `PING` | Vérifier que le serveur répond |
| `2` | `INFO` | Machine, ports, adresses LAN, clients |
| `3` | `STATS` | Compteurs du tableau de bord |
| `4` | `CALC` | Calculer un réseau IPv4 |
| `5` | `PROJECTS` | Lister les projets |
| `6` | `SUBNETS` | Sous-réseaux d'un projet |
| `7` | `DEVICES` | Équipements d'un projet |
| `8` | `HELP` | Aide du protocole |
| `9` | `TEST` | Test complet de la connexion |
| `0` | `QUITTER` | Fermer le client |

Exemples en ligne de commande (depuis un autre poste) :

```bat
run-client.bat --ping 192.168.1.25 9000
run-client.bat --info 192.168.1.25 9000
run-client.bat --calc 192.168.1.0 24 --host 192.168.1.25
run-client.bat --subnets 1 --host 192.168.1.25
run-client.bat --devices 1 --host 192.168.1.25
run-client.bat --selftest 192.168.1.25 9000
```

Le client peut aussi être lancé directement par :

```bat
dotnet run --project src/IPMaster.Client -- 192.168.1.25 9000
dotnet run --project src/IPMaster.Client -- --selftest 192.168.1.25 9000
```

Options : `--host <IP>`, `--port <PORT>`, `--key <CLÉ>` (si `Network:AccessKey` est configurée).

## 4. Tableau de bord

Affiche le nombre de projets, sous-réseaux, équipements et adresses IP distinctes,
l'état du serveur, les dernières opérations, les raccourcis et les adresses de connexion.

## 5. Gestion des projets

1. Menu **Projets** → renseigner le nom (obligatoire), la description et, si souhaité,
   le réseau principal (ex. `192.168.10.0/24`) → **Créer le projet**.
2. Cliquer sur un projet pour consulter ses sous-réseaux, équipements et calculs,
   modifier ses informations ou le supprimer (confirmation demandée).
3. Les anomalies de l'inventaire (doublons, équipements hors plage) sont signalées en haut de la fiche.

## 6. Calculateur IPv4

Saisir une adresse (`192.168.1.0`) et un préfixe (`/24`) ou un masque (`255.255.255.0`),
puis **Calculer**. Le tableau donne réseau, masque, broadcast, première/dernière adresse utilisable,
nombre total d'adresses et d'hôtes.

- **Copier les résultats** place le tableau dans le presse-papiers.
- **Enregistrer le calcul** le range dans un projet.
- **Réinitialiser** vide le formulaire.

## 7. Planificateur de sous-réseaux

- **Mode A – FLSM** : réseau de départ, préfixe initial, nombre de sous-réseaux souhaités.
- **Mode B – VLSM** : réseau principal, préfixe, puis un service par ligne au format
  `Nom;nombre d'hôtes` (ex. `Informatique;100`).

Le tableau affiche pour chaque sous-réseau : adresse réseau, masque, CIDR,
première/dernière adresse, broadcast, hôtes requis, hôtes disponibles et capacité restante.
Si le réseau principal est trop petit, un message l'indique.
**Enregistrer les sous-réseaux** remplace le plan du projet choisi.

## 8. Gestion des équipements

1. Choisir le projet, puis remplir le formulaire (nom et adresse IPv4 obligatoires ;
   MAC, type, service, sous-réseau, emplacement, statut, description facultatifs).
2. Si le sous-réseau est laissé sur « Automatique », l'équipement est rattaché au sous-réseau
   qui contient son adresse.
3. Une adresse déjà utilisée dans le projet est **refusée** avec un message explicatif.
   Les adresses réseau et broadcast d'un sous-réseau ne sont pas affectables.
4. La liste peut être recherchée (nom, IP, MAC, service, emplacement) et filtrée par catégorie
   ou sous-réseau. **Modifier** recharge l'équipement ; **Supprimer** demande une confirmation.

> La détection de doublons ne porte que sur les données saisies dans IP MASTER.

## 9. Rapports

Choisir un projet, consulter le récapitulatif, puis **Générer et télécharger le rapport PDF**
(informations du projet, sous-réseaux, plages disponibles, équipements, anomalies, date de génération).

## 10. Vérification réseau complète

Lancer :

```bat
test-reseau.bat
```

Le script compile la solution, démarre le serveur, vérifie l'API REST, exécute le client C#
en mode `--selftest`, puis arrête le serveur. Le message **SUCCÈS** confirme que le serveur
et le client communiquent correctement.
