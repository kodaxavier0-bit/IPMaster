# IP MASTER 2.1

Application **C# / .NET 8** de conception, de calcul et de gestion des plans d'adressage IPv4,
mise à jour selon le cahier des charges v1.3 (périmètre fonctionnel v1.2) : comptes et
authentification, partage de projets par code, assistant greenfield, reprise CSV d'un réseau
existant, journal de travaux et dossier de passation. Elle conserve l'**architecture
client-serveur** : un serveur central, une **application de bureau Windows WPF**, une interface
web mobile (PWA) optionnelle, une API REST et un client console C# qui se connecte
**par adresse IP et port**.

> Le cahier des charges initial prévoyait Python / Streamlit. Le langage imposé est **C#** :
> toutes les briques ont été traduites (voir le tableau des équivalences plus bas).

---

## 1. Ce qui a été mis à jour

### Nouveautés v1.2 (cahier des charges v1.3)

| Module | Mise en œuvre |
|---|---|
| Comptes et sessions | Connexion par email/mot de passe (PBKDF2), cookie HttpOnly 8 h, rôles ADMIN/USER, changement de mot de passe, anti-bruteforce |
| Partage de projets | Rôles propriétaire / éditeur / lecteur, membres nominatifs, codes d'accès à durée et usages limités, transfert de propriété |
| Assistant greenfield | Modèles de secteur, calcul VLSM, convention de nommage, aperçu et génération en une transaction |
| Reprise brownfield | Import CSV (mapping, aperçu, tout ou rien ou lignes valides), saisie rapide, données partielles |
| Journal de travaux | Entrées automatiques et manuelles, filtres, export CSV, dossier de passation PDF |
| Cycle de vie projet | Mode conception/reprise, statuts brouillon/inventaire/actif/archivé, version, complétude |
| Équipements | Données partielles, provenance (généré/importé/déclaré/vérifié), archivage, vérification terrain |
| Sécurité | Journal d'audit administrateur, contrôles d'accès par projet (anti-IDOR), API REST protégée |
| Application de bureau | **`IPMaster.Desktop` (WPF, .NET 8)** : connexion, tableau de bord, projets, inventaire, journal, comptes et audit — sans navigateur |
| Comptes d'amorçage | `kodaxavier0@gmail.com` / `Admin12345` et `admin@ipmaster.local` / `Admin12345` (à changer après la première connexion) |
| Traçabilité | `AUDIT_LOG` : connexions, créations de comptes, partages, imports, exports et suppressions, avec l'auteur et son adresse IP |

### Socle existant conservé

| Besoin | Mise en œuvre |
|---|---|
| Programmer en C# | Solution .NET 8 : serveur ASP.NET Core, application WPF, client console C#, bibliothèque de protocole |
| Serveur + client sur deux postes | Serveur TCP `0.0.0.0:9000` + client `IPMaster.Client` (IP + port) |
| Téléphone ↔ PC | Interface web responsive installable en **PWA** sur `http://IP:5080` |
| Téléphone ↔ téléphone | Les deux téléphones se connectent au même serveur (PC ou poste .NET) et partagent les données |
| Numéros de port | HTTP/API **5080** et TCP **9000**, modifiables dans `appsettings.json` |
| Design | Nouveau thème bleu réseau, tableau de bord, cartes, navigation mobile, mode sombre de la sidebar |
| Connexion mobile | Page **Connexion mobile** : saisie d'une adresse IP + port, test réel de l'API, ouverture du serveur, partage de l'adresse |
| Client autonome | `publier-client.bat` génère un `.exe` Windows auto-suffisant (sans .NET à installer sur l'autre PC) |
| Fichier global | `global.json` verrouille le projet sur le SDK **.NET 8** |
| Documentation | Guide réseau, protocole, tests de bout en bout, manuel et rapport actualisés |

---

## 2. Architecture

```text
                    ┌─────────────────────────────────────────────┐
                    │        SERVEUR IP MASTER (C# / .NET 8)      │
                    │                                             │
  Téléphone  ──────►│  HTTP  :5080  Interface web + API REST      │
  (PWA)       HTTP  │  TCP   :9000  Protocole JSON (client C#)    │
                    │  PostgreSQL   Projets, comptes, audit…      │
  PC client  ──────►│  (ou SQLite en secours)                     │
  (console C#) TCP  └─────────────────────────────────────────────┘
                              ▲
  Autre PC / tablette ────────┘  HTTP :5080 (navigateur)
```

* **Serveur** : `src/IPMaster.Web` — ASP.NET Core Razor Pages + API REST + serveur TCP en arrière-plan.
* **Client console** : `src/IPMaster.Client` — application C# interactive, utilisable depuis un autre PC.
* **Protocole partagé** : `src/IPMaster.Protocol` — requêtes/réponses JSON, client TCP réutilisable.
* **Base de données** : **PostgreSQL** (`ipmaster`, port 5433) par défaut, créée automatiquement ;
  SQLite (`App_Data/ipmaster.db`) reste disponible en secours via `appsettings.json`.
* **Interface mobile** : la même interface web, responsive et installable (manifest + service worker).

### Ports par défaut

| Port | Protocole | Usage |
|---|---|---|
| `5080` | HTTP | Interface web, API REST `/api`, client mobile / navigateur |
| `9000` | TCP | Client console C# (`IPMaster.Client`), échanges JSON ligne par ligne |

Les deux ports sont configurables dans `src/IPMaster.Web/appsettings.json` :

```json
"Network": {
  "HttpPort": 5080,
  "TcpPort": 9000,
  "AccessKey": "",
  "ApiKey": "",
  "MaxClients": 32,
  "TcpEnabled": true
}
```

---

## 3. Démarrage rapide

### Prérequis
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Une connexion Internet au premier lancement (restauration des paquets NuGet)
- Les deux postes sur le **même réseau Wi-Fi / LAN**

### Lancer le serveur (machine principale)
- Windows : double-clic sur **`run-serveur.bat`** (ou `run.bat`)
- Linux / macOS : `./run.sh`
- Ou en ligne de commande :

```bash
dotnet run --project src/IPMaster.Web
```

La console affiche les adresses à utiliser :

```text
Interface web   : http://localhost:5080
                  http://192.168.1.25:5080   (autre poste / téléphone)
API REST        : http://localhost:5080/api/ping
Serveur TCP     : 0.0.0.0:9000   (client C# : IP + port)
```

### Base de données PostgreSQL (active)

PostgreSQL 18 écoute sur le port **5433**. La base `ipmaster` et le rôle `koda`
sont utilisés par le serveur :

| Paramètre | Valeur |
|---|---|
| Hôte / port | `localhost:5433` |
| Base | `ipmaster` |
| Utilisateur | `koda` |
| Mot de passe | `KODA` |

Configuration dans `src/IPMaster.Web/appsettings.json` :

```json
"Database": {
  "Provider": "Postgres",
  "ConnectionString": "Host=localhost;Port=5433;Database=ipmaster;Username=koda;Password=KODA"
}
```

La base et les tables sont créées automatiquement au premier démarrage (EF Core).
Pour revenir à SQLite sans rien supprimer, remplacer `"Provider": "Postgres"` par
`"Provider": "Sqlite"` : le fichier `src/IPMaster.Web/App_Data/ipmaster.db` reste intact.

### Lancer l'application de bureau Windows (WPF)

C'est l'interface de bureau principale, exigée par le cahier des charges (pas de navigateur) :

```bat
run-desktop.bat
```

Le script compile la solution si nécessaire, démarre le serveur C# dans une fenêtre séparée,
puis ouvre `IPMaster.Desktop`. L'écran de connexion demande :

| Champ | Valeur par défaut |
|---|---|
| Serveur | `http://localhost:5080` (ou `http://IP_DU_SERVEUR:5080`) |
| Email | `kodaxavier0@gmail.com` |
| Mot de passe | `Admin12345` (à changer après la première connexion) |

L'application de bureau propose : tableau de bord, liste et création de projets, inventaire
(sous-réseaux et équipements), journal de travaux, changement de mot de passe, et — pour un
compte **ADMIN** — la liste des comptes et le journal d'audit « qui a fait quoi ».

Publication d'un exécutable autonome :

```bat
publier-desktop.bat
```

Le résultat se trouve dans `publish\desktop-win-x64\IPMaster.Desktop.exe` ; le serveur doit
être démarré séparément (`run-serveur.bat`).

### Connecter un second PC (client C#)

```bat
run-client.bat
```

Le client demande l'adresse IP et le port, ou directement :

```bat
run-client.bat 192.168.1.25 9000
```

Menu du client : `PING`, `INFO`, `STATS`, `CALC`, `PROJECTS`, `SUBNETS`, `DEVICES`, `HELP`, `TEST`.

Commandes directes (sans menu) :

```bat
run-client.bat --ping 192.168.1.25 9000
run-client.bat --info 192.168.1.25 9000
run-client.bat --calc 192.168.1.0 24 --host 192.168.1.25
run-client.bat --subnets 1 --host 192.168.1.25
run-client.bat --selftest 192.168.1.25 9000
```

Options : `--host <IP>`, `--port <PORT>`, `--key <CLÉ>`.

### Connecter un téléphone / une tablette

1. Ouvrir le navigateur du téléphone.
2. Saisir `http://ADRESSE_IP_DU_SERVEUR:5080` (ex. `http://192.168.1.25:5080`).
3. Depuis l'application, ouvrir **Connexion mobile** pour vérifier l'IP et le port,
   tester un autre serveur ou partager l'adresse.
4. Optionnel : « Ajouter à l'écran d'accueil » pour installer la PWA.

### Page « Connexion mobile »

La page `/Connexion` (menu **Système → Connexion mobile**) permet de :

- lire et copier l'adresse HTTP et l'adresse TCP du serveur courant ;
- saisir une **adresse IP + port HTTP** et lancer un vrai test (`/api/ping` et `/api/info`) ;
- ouvrir directement l'application d'un autre serveur IP MASTER ;
- partager l'adresse sur le téléphone (Web Share) ;
- consulter les trois modes : PC → PC, téléphone → PC, téléphone ↔ téléphone.

### Téléphone ↔ téléphone

Les deux téléphones ouvrent la même URL du serveur et travaillent sur les mêmes projets.
Le serveur central évite les problèmes de synchronisation ; il tourne sur un PC du réseau
(le serveur C# ne s'installe pas sur un téléphone). Les deux téléphones sont donc deux
clients du même serveur.

### Pare-feu Windows

Le plus simple, une seule fois : double-clic sur **`autoriser-pare-feu.bat`**
(le script demande l'élévation administrateur et ouvre les ports 5080 et 9000).

Équivalent manuel, dans PowerShell **en administrateur** :

```powershell
New-NetFirewallRule -DisplayName "IP MASTER" -Direction Inbound -LocalPort 5080,9000 -Protocol TCP -Action Allow
```

### Client C# autonome pour un autre PC

Si le second PC n'a pas le SDK .NET, générer un exécutable auto-suffisant :

```bat
publier-client.bat
```

Puis copier le dossier `publish\client-win-x64` sur l'autre PC et lancer :

```bat
IPMaster.Client.exe 192.168.1.25 9000
```

### Vérifier toute la chaîne client-serveur

```bat
test-reseau.bat
```

Ce script compile, démarre le serveur, attend l'API, teste un calcul, lance le client TCP
en mode `--selftest`, refait le test via l'**adresse LAN** (comme un autre poste) et vérifie
l'en-tête **CORS** utilisé par le mobile, puis arrête le serveur. Résultat attendu : **SUCCÈS**.

---

## 4. API REST (port 5080)

| Méthode | Route | Description |
|---|---|---|
| `GET` | `/api/ping` | Vérifie que le serveur répond (public) |
| `GET` | `/api/info` | Machine, ports, adresses LAN, clients connectés (public) |
| `GET` | `/api/help` | Commandes du protocole (public) |
| `POST` | `/api/calc` | Calcul IPv4 (`{"ip":"192.168.1.0","prefix":24}`) (public) |
| `POST` | `/api/auth/login` | Connexion (cookie de session) — utilisée par le bureau et le mobile |
| `POST` | `/api/auth/logout` | Ferme la session |
| `GET` | `/api/auth/me` | Compte de la session courante |
| `POST` | `/api/auth/change-password` | Change le mot de passe du compte connecté |
| `GET` | `/api/stats` | Compteurs du tableau de bord (session ou clé) |
| `GET` | `/api/projects` | Liste des projets accessibles (session ou clé) |
| `POST` | `/api/projects` | Crée un projet (session ou clé) |
| `GET` | `/api/projects/{id}` | Projet complet (sous-réseaux, équipements, calculs) |
| `GET` | `/api/projects/{id}/subnets` | Sous-réseaux d'un projet |
| `GET` | `/api/projects/{id}/devices` | Équipements d'un projet |
| `GET` | `/api/projects/{id}/journal` | Journal de travaux d'un projet |
| `GET` | `/api/users` | Comptes (ADMIN ou clé serveur) |
| `GET` | `/api/audit` | Journal d'audit filtrable (ADMIN ou clé serveur) |

Les routes de données acceptent soit le **cookie de session** obtenu par `/api/auth/login`,
soit l'en-tête **`X-Api-Key`** (ou `?apiKey=`) configuré dans `appsettings.json`.
Les routes `/api/users` et `/api/audit` sont réservées à un compte **ADMIN**.

Exemples :

```bash
curl http://localhost:5080/api/ping
curl -X POST http://localhost:5080/api/calc -H "Content-Type: application/json" \
     -d '{"ip":"192.168.1.0","prefix":24}'
curl -c cookies.txt -X POST http://localhost:5080/api/auth/login \
     -H "Content-Type: application/json" \
     -d '{"email":"kodaxavier0@gmail.com","password":"Admin12345"}'
curl -b cookies.txt http://localhost:5080/api/projects
```

---

## 5. Protocole TCP (port 9000)

Transport : **une requête JSON par ligne**, une réponse JSON par ligne, encodage UTF-8.

```json
{"type":"CALC","ip":"192.168.1.0","prefix":24}
```

```json
{"ok":true,"command":"CALC","message":null,"data":{"network":"192.168.1.0","mask":"255.255.255.0","broadcast":"192.168.1.255","usableHosts":254}}
```

| Commande | Champs | Rôle |
|---|---|---|
| `PING` | — | Vérifier la connexion |
| `INFO` | — | Machine, ports, adresses LAN, clients |
| `STATS` | — | Compteurs (projets, sous-réseaux, équipements, IP) |
| `CALC` | `ip`, `prefix` ou `mask` | Calcul IPv4 |
| `PROJECTS` | — | Liste des projets |
| `SUBNETS` | `projectId` | Sous-réseaux d'un projet |
| `DEVICES` | `projectId` | Équipements d'un projet |
| `HELP` | — | Aide du protocole |

Sécurité facultative : renseigner `Network:AccessKey` dans `appsettings.json` ; le client
doit alors envoyer la même clé (`--key` ou champ `accessKey`). Par défaut, la clé est vide
(réseau local de confiance).

---

## 6. Tests

```bash
dotnet test tests/IPMaster.Tests
```

```bat
test.bat          :: tests unitaires (calculs, planification, équipements)
test-reseau.bat   :: test de bout en bout API + TCP + client C#
```

---

## 7. Structure de la solution

```text
IP_MASTER/
├── IPMaster.sln
├── global.json                     verrouillage du SDK .NET 8
├── src/
│   ├── IPMaster.Protocol/          protocole JSON, NetClient, DTO réseau
│   ├── IPMaster.Web/               SERVEUR
│   │   ├── Program.cs              configuration HTTP/TCP, API, démarrage
│   │   ├── Api/                    API REST (ping, info, stats, projets, calc)
│   │   ├── Core/                   IpCalculator, SubnetPlanner, Validators, ConflictChecker
│   │   ├── Database/               AppDbContext, Models (SQLite / EF Core)
│   │   ├── Services/               ProjectService, DeviceService, ReportService,
│   │   │                           ActivityService, NetworkInfoService,
│   │   │                           TcpServerService, TcpCommandProcessor
│   │   ├── Pages/                  interface web (dont Connexion.cshtml et Reseau.cshtml)
│   │   └── wwwroot/                CSS, JS, manifest PWA, service worker, icônes
│   └── IPMaster.Client/            CLIENT console C# (IP + port)
│   └── IPMaster.Desktop/           APPLICATION DE BUREAU Windows (WPF, .NET 8)
│       ├── LoginWindow.xaml        connexion au serveur (email/mot de passe)
│       ├── MainWindow.xaml         tableau de bord, projets, inventaire, journal
│       ├── ChangePasswordWindow.xaml
│       └── ApiClient.cs            client HTTP avec cookie de session
├── tests/IPMaster.Tests/           tests xUnit
├── docs/                           cahier des charges, architecture, manuel, tests, rapport
├── scripts/test-reseau.ps1         test de bout en bout (loopback + adresse LAN + CORS)
├── scripts/autoriser-pare-feu.ps1  ouverture des ports 5080 / 9000
├── run-serveur.bat  run-client.bat  test-reseau.bat
├── run-desktop.bat  publier-desktop.bat
├── autoriser-pare-feu.bat  publier-client.bat
├── run.sh  run-client.sh  test.bat
├── requirements.txt  README.md
```

---

## 8. Choix de conception

- **Calculs** : arithmétique 32 bits ; `/31 = 2` hôtes (RFC 3021) et `/32 = 1`.
- **VLSM** : besoins triés par ordre décroissant, blocs alignés sur les frontières CIDR,
  refus explicite si le réseau principal est insuffisant.
- **Doublons** : contrôle applicatif + index unique `(projet, adresse IP)`.
- **Réseau** : le serveur écoute sur `0.0.0.0` pour être joignable depuis un autre poste ;
  le client TCP a un délai de connexion, un journal des échanges et un test automatique.
- **Design** : palette bleu réseau, sidebar sombre, cartes claires, tableaux lisibles,
  navigation mobile par tiroir, PWA installable, respect de `prefers-reduced-motion`.
- **Sécurité** : validation serveur, jetons anti-CSRF, suppressions avec confirmation,
  clé d'accès TCP facultative, limite de taille des requêtes (16 Ko) et nombre de clients.

## 9. Équivalences avec le cahier des charges (Python → C#)

| Cahier des charges | Version C# |
|---|---|
| Python | C# / .NET 8 |
| Streamlit | Application de bureau **WPF** (`IPMaster.Desktop`) + ASP.NET Core Razor Pages pour le mobile |
| `ipaddress` | `Core/IpCalculator.cs`, `Core/Validators.cs` |
| SQLite + SQLAlchemy | **PostgreSQL** + Entity Framework Core (Npgsql) ; SQLite conservé en secours |
| ReportLab | QuestPDF |
| pytest | xUnit |
| Application web locale | Serveur HTTP + API + serveur TCP + client console C# |

## 10. Données et rapports

- Base : **PostgreSQL** `ipmaster` sur `localhost:5433` (utilisateur `koda`) ;
  SQLite de secours : `src/IPMaster.Web/App_Data/ipmaster.db`.
- PDF : `src/IPMaster.Web/reports/` et téléchargement depuis l'application.
- Aucune donnée n'est envoyée vers Internet : tout reste sur le serveur local.
