# Rapport de projet – IP MASTER 2.0

## 1. Contexte et objectifs

IP MASTER est une application de conception, de calcul et de gestion des plans d'adressage IPv4.
Le cahier des charges initial (`docs/Cahier_des_charges.txt`) prévoyait Python et Streamlit.
Le langage imposé pour la réalisation est **C# / .NET 8**.

L'objectif est de fournir une application fiable, présentable et démontrable, couvrant :

- le calcul des paramètres d'un réseau IPv4 ;
- le découpage FLSM et VLSM ;
- l'inventaire des équipements et la détection des doublons ;
- la gestion de projets indépendants ;
- la génération de rapports PDF ;
- une **communication réelle entre deux postes** (serveur et client).

## 2. Démarche

1. **Analyse** du cahier des charges et des critères de validation.
2. **Conception** en trois couches : présentation, logique métier, données.
3. **Ajout d'une couche réseau** : serveur TCP + API REST + client console C#.
4. **Développement par modules** : calculs, planification, équipements, projets, rapports.
5. **Design** : thème bleu réseau, tableau de bord, responsive, PWA.
6. **Tests** : tests unitaires xUnit, test de bout en bout `test-reseau.bat`, tests manuels.

## 3. Architecture technique

```text
Téléphone / navigateur ── HTTP :5080 ──┐
PC client console C#   ── TCP  :9000 ──┤──► Serveur IP MASTER (ASP.NET Core)
Autre PC / tablette    ── HTTP :5080 ──┘         │
                                                ├── Core (calculs, validation)
                                                ├── Services (projets, équipements, rapports)
                                                ├── API REST /api
                                                ├── Serveur TCP JSON
                                                └── SQLite (EF Core)
```

| Élément | Technologie | Rôle |
|---|---|---|
| Langage | C# / .NET 8 | Ensemble de la solution |
| Interface web | ASP.NET Core Razor Pages | Présentation, formulaires, tableaux |
| Design | CSS moderne + PWA | Responsive, installable sur téléphone |
| API REST | Minimal API `/api` | Clients mobiles et intégrations |
| Serveur TCP | `TcpListener` + JSON | Communication client console |
| Client | Console C# `IPMaster.Client` | Connexion par IP et port |
| Base | SQLite + EF Core | Persistance locale |
| PDF | QuestPDF | Rapports récapitulatifs |
| Tests | xUnit | Calculs, planification, équipements, protocole |

## 4. Choix de calcul

- Arithmétique sur entiers 32 bits, sans dépendance externe.
- Préfixes `/31` et `/32` conformes à la RFC 3021 et aux règles IPv4.
- VLSM : besoins triés par ordre décroissant, blocs alignés sur les frontières CIDR,
  refus explicite si le réseau principal est insuffisant.
- Détection des doublons applicative + index unique `(projet, adresse IP)`.

## 5. Communication client-serveur

Le serveur écoute sur **deux ports** :

- **5080/HTTP** : interface web, API REST, client mobile/PWA ;
- **9000/TCP** : protocole JSON pour le client console C#.

Le protocole est volontairement simple : une requête JSON par ligne, une réponse JSON par ligne.
Il permet de vérifier la connexion (`PING`), d'obtenir les informations du serveur (`INFO`),
les compteurs (`STATS`), un calcul IPv4 (`CALC`), les projets (`PROJECTS`), les sous-réseaux
(`SUBNETS`) et les équipements (`DEVICES`).

Une **clé d'accès facultative** et une limite de taille des requêtes renforcent la robustesse.
Le serveur TCP est isolé : une erreur réseau ne bloque pas l'interface web.

## 6. Design et ergonomie

- Palette bleu réseau, sidebar sombre, cartes claires et ombres discrètes.
- Tableau de bord avec indicateurs, état du serveur et adresses de connexion.
- Navigation mobile par tiroir, tableaux défilants, boutons adaptés au tactile.
- Page « Réseau & clients » qui rend la démonstration client-serveur visible.
- PWA : manifest, icônes, service worker, installation sur l'écran d'accueil.
- Accessibilité : contrastes, focus visibles, respect de `prefers-reduced-motion`.

## 7. Difficultés rencontrées et solutions

| Difficulté | Solution |
|---|---|
| Traduire le cahier des charges Python en C# | Correspondance module par module (tableau dans le README) |
| Rendre l'application joignable depuis un autre poste | Écoute sur `0.0.0.0`, affichage des adresses LAN, pare-feu documenté |
| Démontrer une vraie communication | Serveur TCP + client console + test automatique `test-reseau.bat` |
| Conserver une interface agréable sur mobile | Refonte CSS responsive, menu tiroir, PWA |
| Éviter les blocages réseau | Serveur TCP en arrière-plan, réponses d'erreur JSON, délais et limites |
| Vérifier la cohérence des calculs | Tests xUnit inspirés du plan de test du cahier des charges |

## 8. Résultats

Les critères de validation du cahier des charges sont couverts :

- [x] Calculateur IPv4 exact, y compris /31 et /32.
- [x] Découpage FLSM et VLSM sans chevauchement.
- [x] Projets créés, modifiés et supprimés.
- [x] Équipements enregistrés, recherchés et filtrés.
- [x] Doublons d'adresses refusés.
- [x] Données conservées après fermeture (SQLite).
- [x] Rapports PDF générés et téléchargeables.
- [x] Navigation fluide entre les modules.
- [x] Serveur et client C# communiquant par IP et port.
- [x] Interface utilisable depuis un téléphone (PWA).

## 9. Perspectives

- Découverte automatique des équipements du réseau.
- Gestion multi-utilisateurs et rôles.
- IPv6 complet.
- Import / export de plans d'adressage.
- Historique détaillé des modifications.
- Déploiement HTTPS et service Windows/Linux.
- Application mobile native .NET MAUI s'appuyant sur l'API REST existante.

## 10. Conclusion

IP MASTER 2.0 répond au cahier des charges initial tout en apportant une dimension
client-serveur concrète : un serveur C# central, une interface web moderne et mobile,
une API REST et un client console qui se connecte par adresse IP et port.
L'application est testée, documentée et prête pour la démonstration orale.
