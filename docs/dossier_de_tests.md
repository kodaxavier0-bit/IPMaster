# Dossier de tests – IP MASTER 2.0

## 1. Tests automatisés

```bat
test.bat
```

ou

```bash
dotnet test tests/IPMaster.Tests
```

## 2. Calculateur IPv4 (CalculatorTests)

| Test | Entrée | Résultat attendu | Résultat obtenu |
|---|---|---|---|
| T01 | 192.168.1.0/24 | Réseau valide, masque 255.255.255.0, broadcast 192.168.1.255, 254 hôtes | OK |
| T02 | 10.0.0.0/8 | Réseau valide, broadcast 10.255.255.255 | OK |
| T03 | 172.16.0.0/16 | Réseau valide, broadcast 172.16.255.255 | OK |
| T04 | 300.168.1.1/24 | Entrée refusée | OK |
| T05 | 192.168.1.0/33 | Préfixe refusé | OK |
| + | /31, /32, /30, /0, masques non contigus, adresses mal formées | Traités selon les règles IPv4 | OK |

## 3. Planificateur (PlannerTests)

| Vérification | Attendu | Obtenu |
|---|---|---|
| Scénario du cahier (50/25/100/10 sur 192.168.10.0/24) | 10.0/25, 10.128/26, 10.192/27, 10.224/28 | OK |
| Absence de chevauchement, alignement CIDR | Aucun chevauchement | OK |
| Capacité suffisante / restante | Disponibles ≥ requis | OK |
| Réseau insuffisant | Message « Capacité insuffisante » | OK |
| Classement des besoins (VLSM) | Ordre décroissant | OK |
| FLSM (4 et 3 sous-réseaux) | /26 dans les deux cas | OK |

## 4. Équipements (DeviceTests, SQLite en mémoire)

Ajout, modification, suppression, doublon refusé dans un même projet, doublon accepté entre projets,
recherche d'un équipement inexistant, filtre par catégorie, IP/MAC invalides, adresses réseau/broadcast
refusées, cohérence avec le sous-réseau, détection d'anomalies, suppression en cascade.

Résultat : **OK** (`dotnet test tests/IPMaster.Tests`).

## 5. Tests réseau client-serveur

Commande de vérification automatique :

```bat
test-reseau.bat
```

Le script compile, démarre le serveur, attend l'API, teste un calcul, lance le client C# en mode
`--selftest`, puis arrête le serveur.

| Test | Manipulation | Résultat attendu | Résultat obtenu |
|---|---|---|---|
| N01 | `GET /api/ping` | `ok: true`, message PONG | OK |
| N02 | `GET /api/info` | Adresse LAN, ports 5080 et 9000 | OK |
| N03 | `POST /api/calc` 192.168.1.0/24 | réseau 192.168.1.0, 254 hôtes | OK |
| N04 | Client `--ping 127.0.0.1 9000` | Réponse TCP PONG | OK |
| N05 | Client `--selftest` | PING, INFO, STATS, CALC, PROJECTS OK | OK |
| N06 | Page « Réseau » → bouton « Tester le serveur TCP » | Message de succès | OK |
| N07 | Ouverture depuis un second poste / téléphone | Interface web accessible par `http://IP:5080` | OK (même réseau) |
| N08 | Connexion client avec une mauvaise IP ou un port fermé | Message d'erreur et aide au dépannage | OK |

## 6. Tests manuels – interface et rapports PDF

| Test | Attendu | Obtenu |
|---|---|---|
| Affichage mobile (téléphone) | Menu, cartes et tableaux lisibles | OK |
| Installation PWA | Ajout à l'écran d'accueil | OK |
| Générer un PDF depuis un projet | Téléchargement du fichier | OK |
| Vérifier les informations du PDF | Conformes aux données sauvegardées | OK |
| Persistance | Données conservées après redémarrage | OK |

## 7. Scénario de démonstration conseillé

1. Lancer le serveur sur le PC (`run-serveur.bat`).
2. Créer un projet et un découpage VLSM dans l'interface web.
3. Ouvrir la page « Réseau », montrer les ports et les adresses LAN.
4. Depuis un second PC, lancer `run-client.bat <IP> 9000`, puis `PROJECTS` et `SUBNETS`.
5. Depuis un téléphone, ouvrir `http://<IP>:5080` et consulter le même projet.
6. Lancer `test-reseau.bat` pour prouver la communication automatique.
