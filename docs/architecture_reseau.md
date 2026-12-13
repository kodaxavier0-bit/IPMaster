# Architecture réseau – IP MASTER 2.0

## 1. Vue d'ensemble

IP MASTER est une application **C# / .NET 8** organisée en trois couches :

1. **Présentation** : interface web ASP.NET Core (Razor Pages), responsive et installable en PWA.
2. **Logique métier** : calculs IPv4, FLSM/VLSM, validation, détection des conflits.
3. **Données** : SQLite via Entity Framework Core.

Un quatrième composant assure la communication : le **serveur TCP** intégré, qui expose
les mêmes données à l'application cliente console C#.

```text
┌──────────────────────────┐        HTTP :5080        ┌──────────────────────────────┐
│ Téléphone / navigateur   │ ───────────────────────► │                              │
│ Interface web + PWA      │ ◄─────────────────────── │        SERVEUR IP MASTER     │
└──────────────────────────┘                          │        ASP.NET Core          │
                                                      │                              │
┌──────────────────────────┐        TCP :9000         │  • Razor Pages               │
│ PC client C#             │ ───────────────────────► │  • API REST /api             │
│ IPMaster.Client          │ ◄─────────────────────── │  • Serveur TCP JSON          │
└──────────────────────────┘                          │  • EF Core + SQLite          │
                                                      │  • QuestPDF                  │
┌──────────────────────────┐        HTTP :5080        │                              │
│ Autre PC / tablette      │ ───────────────────────► │                              │
└──────────────────────────┘                          └──────────────────────────────┘
                                                                     │
                                                              App_Data/ipmaster.db
```

## 2. Flux de communication

### 2.1 Client web / téléphone

1. Le client ouvre `http://IP_SERVEUR:5080`.
2. Le serveur retourne la page HTML, le CSS, le JS et le manifest PWA.
3. Les formulaires sont traités côté serveur (Razor Pages) avec validation.
4. Les clients mobiles peuvent aussi appeler l'API REST (`/api/...`) pour des intégrations.
5. La page **`/Connexion`** permet de saisir une autre **adresse IP + port HTTP**, de tester
   réellement `/api/ping` et `/api/info`, puis d'ouvrir ce serveur. Elle affiche aussi
   l'adresse TCP à utiliser par le client console C#.

### 2.2 Client console C#

1. Le client demande l'adresse IP et le port TCP (par défaut `9000`).
2. Il ouvre une connexion TCP avec `TcpClient`.
3. Il envoie une requête JSON sur une ligne : `{"type":"PING"}`.
4. Le serveur traite la requête dans un scope DI, interroge SQLite si nécessaire.
5. Il renvoie une réponse JSON sur une ligne.
6. La connexion reste ouverte pour les commandes suivantes (menu interactif).

### 2.3 Séquence d'un calcul

```text
Client C#                 Serveur TCP                  Services / SQLite
   │                         │                               │
   │ {"type":"CALC",         │                               │
   │  "ip":"192.168.1.0",    │                               │
   │  "prefix":24}           │                               │
   ├────────────────────────►│                               │
   │                         │ IpCalculator.TryCalculate     │
   │                         ├──────────────────────────────►│
   │                         │◄──────────────────────────────┤
   │ {"ok":true,             │                               │
   │  "command":"CALC",      │                               │
   │  "data":{...}}          │                               │
   │◄────────────────────────┤                               │
```

## 3. Ports et configuration

| Port | Protocole | Écoute | Usage |
|---|---|---|---|
| 5080 | HTTP | `0.0.0.0` | Interface web, API REST, PWA |
| 9000 | TCP | `0.0.0.0` | Protocole JSON du client C# |

Configuration (`src/IPMaster.Web/appsettings.json`) :

```json
"Network": {
  "HttpPort": 5080,
  "TcpPort": 9000,
  "AccessKey": "",
  "MaxClients": 32,
  "TcpEnabled": true
}
```

- `AccessKey` : si non vide, chaque requête TCP doit contenir la même clé.
- `MaxClients` : limite de connexions TCP simultanées.
- `TcpEnabled` : permet de désactiver le serveur TCP sans arrêter le web.

## 4. Protocole JSON

Format : **NDJSON** (Newline Delimited JSON), UTF-8, une requête et une réponse par ligne.

### Requête

```json
{
  "type": "SUBNETS",
  "projectId": 1,
  "accessKey": null
}
```

### Réponse

```json
{
  "ok": true,
  "command": "SUBNETS",
  "error": null,
  "message": null,
  "serverTime": "2026-01-01T10:00:00",
  "data": {
    "projectId": 1,
    "project": "Réseau du laboratoire",
    "subnets": []
  }
}
```

### Commandes

| Commande | Champs obligatoires | Résultat |
|---|---|---|
| `PING` | — | `pong`, machine, ports, clients |
| `INFO` | — | Informations complètes du serveur |
| `STATS` | — | Compteurs du tableau de bord |
| `CALC` | `ip`, `prefix` ou `mask` | Résultat IPv4 |
| `PROJECTS` | — | Liste des projets |
| `SUBNETS` | `projectId` | Sous-réseaux |
| `DEVICES` | `projectId` | Équipements |
| `HELP` | — | Aide |

### Limites et robustesse

- Requête maximale : **16 Ko**.
- Délai d'inactivité : **30 minutes** par connexion.
- Nombre de clients simultanés : **32** par défaut.
- Toute exception est convertie en réponse `ok:false` avec un message lisible.
- Le serveur TCP ne bloque jamais l'interface web : s'il ne peut pas ouvrir le port,
  l'application web continue de fonctionner et la page « Réseau » affiche l'erreur.

## 5. Déploiement sur deux postes

### Poste serveur

```bat
run-serveur.bat
```

Relever l'adresse IPv4 affichée (ex. `192.168.1.25`).

### Poste client

```bat
run-client.bat 192.168.1.25 9000
```

### Téléphone

Ouvrir `http://192.168.1.25:5080`, puis la page **Connexion mobile** pour vérifier
l'adresse et le port. Installer la PWA depuis le menu du navigateur si souhaité.

### Téléphone ↔ téléphone

Les deux téléphones sont clients du **même serveur** (le PC qui exécute
`run-serveur.bat`). Ils voient les mêmes projets et les mêmes équipements.

### Pare-feu

Automatique (double-clic, élévation demandée) :

```bat
autoriser-pare-feu.bat
```

Manuel :

```powershell
New-NetFirewallRule -DisplayName "IP MASTER" -Direction Inbound -LocalPort 5080,9000 -Protocol TCP -Action Allow
```

### Client C# sans SDK .NET

```bat
publier-client.bat
```

Le dossier `publish\client-win-x64` contient un exécutable autonome à copier sur l'autre PC.

## 6. Dépannage

| Symptôme | Cause probable | Solution |
|---|---|---|
| `Connexion impossible` côté client | Serveur arrêté ou mauvaise IP | Lancer `run-serveur.bat`, vérifier l'IP |
| `Connection refused` | Port 9000 fermé | Vérifier le pare-feu, la page « Réseau » |
| Page inaccessible depuis le téléphone | Réseaux différents / pare-feu | Même Wi-Fi, autoriser le port 5080 |
| `Accès refusé : clé d'accès invalide` | `AccessKey` renseignée | Fournir la même clé au client |
| Port déjà utilisé | Autre instance | Arrêter l'autre instance ou changer le port |
| PWA non installable | HTTP non sécurisé ou navigateur ancien | Utiliser Chrome/Edge récent, servir en HTTPS si besoin |

## 7. Choix de sécurité

- Aucune commande système exécutée à partir des entrées utilisateur.
- Validation systématique des adresses, préfixes, MAC et noms.
- Requêtes TCP limitées en taille et en durée.
- Clé d'accès facultative pour un réseau partagé.
- Données conservées localement, aucune dépendance cloud.
- Suppressions confirmées côté interface web.

## 8. Limites de la version

- Pas de découverte automatique des équipements du réseau physique.
- Pas de gestion multi-utilisateurs avec rôles.
- Pas d'IPv6 avancé.
- Le serveur doit tourner sur un poste .NET (PC) ; les téléphones sont clients via HTTP/PWA.
- La détection des doublons porte uniquement sur l'inventaire IP MASTER.
