using System.Net.Sockets;
using System.Text;
using IPMaster.Protocol;

namespace IPMaster.Client;

/// <summary>
/// Client console C# de IP MASTER. Il se connecte au serveur TCP (IP + port),
/// par exemple depuis un autre PC du réseau : IPMaster.Client 192.168.1.25 9000
/// </summary>
internal static class Program
{
    private const int DefaultPort = 9000;
    private static readonly ConsoleColor Accent = ConsoleColor.Cyan;

    public static async Task<int> Main(string[] args)
    {
        SetupConsole();

        if (args.Any(a => a is "--help" or "-h" or "/?"))
        {
            PrintHelp();
            return 0;
        }

        var tokens = args.ToList();
        var command = tokens.FirstOrDefault(t =>
            t.StartsWith("--", StringComparison.Ordinal) && t is not ("--host" or "--port" or "--key"));
        if (command is not null) tokens.Remove(command);

        var (host, port, key) = ExtractConnection(tokens);

        // Les commandes sans argument propre acceptent aussi la forme courte :
        //   IPMaster.Client --selftest 192.168.1.25 9000
        if (command is null or "--ping" or "--info" or "--stats" or "--projects" or "--selftest")
            ParseEndpoint(tokens, ref host, ref port);

        try
        {
            return command switch
            {
                null => await InteractiveAsync(host, port, key),
                "--ping" => await OneShotAsync(host, port, key, new NetRequest { Type = NetCommands.Ping }),
                "--info" => await OneShotAsync(host, port, key, new NetRequest { Type = NetCommands.Info }),
                "--stats" => await OneShotAsync(host, port, key, new NetRequest { Type = NetCommands.Stats }),
                "--projects" => await OneShotAsync(host, port, key, new NetRequest { Type = NetCommands.Projects }),
                "--calc" => await CalcAsync(host, port, key, tokens),
                "--subnets" => await ProjectCommandAsync(host, port, key, tokens, NetCommands.Subnets),
                "--devices" => await ProjectCommandAsync(host, port, key, tokens, NetCommands.Devices),
                "--selftest" => await SelfTestAsync(host, port, key),
                _ => UnknownCommand(command)
            };
        }
        catch (SocketException ex)
        {
            PrintError($"Connexion impossible : {ex.Message}");
            PrintTroubleshooting(host, port);
            return 2;
        }
        catch (Exception ex)
        {
            PrintError(ex.Message);
            return 1;
        }
    }

    // ------------------------------------------------------------------ UI

    private static void SetupConsole()
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;
        }
        catch
        {
            // Certains terminaux n'acceptent pas le changement d'encodage.
        }

        try { Console.Title = "IP MASTER – Client C#"; } catch { /* pas de console */ }
    }

    private static void PrintBanner()
    {
        // Console.Clear() échoue quand la sortie est redirigée (script, CI, pipe).
        try { Console.Clear(); } catch (IOException) { }
        WriteLine("", ConsoleColor.White);
        WriteLine("  ╔══════════════════════════════════════════════════════════╗", Accent);
        WriteLine("  ║                 IP MASTER  ·  CLIENT C#                  ║", Accent);
        WriteLine("  ║        Connexion au serveur par adresse IP et port       ║", Accent);
        WriteLine("  ╚══════════════════════════════════════════════════════════╝", Accent);
        WriteLine("", ConsoleColor.White);
    }

    private static async Task<int> InteractiveAsync(string host, int port, string? key)
    {
        PrintBanner();
        WriteLine("  Laissez vide pour utiliser la valeur entre crochets.", ConsoleColor.DarkGray);
        WriteLine("", ConsoleColor.White);

        host = Prompt("Adresse IP ou nom du serveur", host);
        port = PromptPort(port);
        var accessKey = PromptOptional("Clé d'accès TCP (facultatif)", key);

        await using var client = await ConnectWithRetryAsync(host, port);

        WriteLine("", ConsoleColor.White);
        WriteLine($"  Connecté à {client.EndPoint}", ConsoleColor.Green);
        WriteLine($"  Tapez un numéro puis Entrée. Le serveur reste joignable depuis un autre poste.", ConsoleColor.DarkGray);

        while (true)
        {
            WriteLine("", ConsoleColor.White);
            WriteLine("  ┌──────────────────────────────────────────────────────────┐", ConsoleColor.DarkCyan);
            WriteLine("  │  1  PING          Vérifier que le serveur répond         │", ConsoleColor.DarkCyan);
            WriteLine("  │  2  INFO          Informations et adresses du serveur    │", ConsoleColor.DarkCyan);
            WriteLine("  │  3  STATS         Compteurs du tableau de bord           │", ConsoleColor.DarkCyan);
            WriteLine("  │  4  CALC          Calculer un réseau IPv4                │", ConsoleColor.DarkCyan);
            WriteLine("  │  5  PROJECTS      Lister les projets                     │", ConsoleColor.DarkCyan);
            WriteLine("  │  6  SUBNETS       Sous-réseaux d'un projet               │", ConsoleColor.DarkCyan);
            WriteLine("  │  7  DEVICES       Équipements d'un projet                │", ConsoleColor.DarkCyan);
            WriteLine("  │  8  HELP          Commandes du protocole                 │", ConsoleColor.DarkCyan);
            WriteLine("  │  9  TEST          Test complet de la connexion           │", ConsoleColor.DarkCyan);
            WriteLine("  │  0  QUITTER       Fermer le client                       │", ConsoleColor.DarkCyan);
            WriteLine("  └──────────────────────────────────────────────────────────┘", ConsoleColor.DarkCyan);

            var choice = Prompt("Votre choix", "1");
            try
            {
                switch (choice)
                {
                    case "0": return 0;
                    case "1": await ShowAsync(client, new NetRequest { Type = NetCommands.Ping, AccessKey = accessKey }); break;
                    case "2": await ShowAsync(client, new NetRequest { Type = NetCommands.Info, AccessKey = accessKey }); break;
                    case "3": await ShowAsync(client, new NetRequest { Type = NetCommands.Stats, AccessKey = accessKey }); break;
                    case "4": await AskAndShowCalcAsync(client, accessKey); break;
                    case "5": await ShowAsync(client, new NetRequest { Type = NetCommands.Projects, AccessKey = accessKey }); break;
                    case "6": await AskProjectAndShowAsync(client, accessKey, NetCommands.Subnets); break;
                    case "7": await AskProjectAndShowAsync(client, accessKey, NetCommands.Devices); break;
                    case "8": await ShowAsync(client, new NetRequest { Type = NetCommands.Help, AccessKey = accessKey }); break;
                    case "9": await RunSelfTestOnClientAsync(client, accessKey); break;
                    default: PrintError("Choix invalide."); break;
                }
            }
            catch (IOException ex)
            {
                PrintError("Connexion perdue : " + ex.Message);
                return 3;
            }
            catch (SocketException ex)
            {
                PrintError("Connexion perdue : " + ex.Message);
                return 3;
            }
        }
    }

    private static async Task<NetClient> ConnectWithRetryAsync(string host, int port)
    {
        while (true)
        {
            try
            {
                WriteLine($"  Connexion à {host}:{port}…", ConsoleColor.DarkGray);
                return await NetClient.ConnectAsync(host, port);
            }
            catch (Exception ex)
            {
                PrintError($"Échec : {ex.Message}");
                PrintTroubleshooting(host, port);
                WriteLine("", ConsoleColor.White);
                var retry = Prompt("Réessayer ? (O/n)", "O");
                if (retry.StartsWith("n", StringComparison.OrdinalIgnoreCase)) throw;
                host = Prompt("Adresse du serveur", host);
                port = PromptPort(port);
            }
        }
    }

    // ------------------------------------------------------------ one shots

    private static async Task<int> OneShotAsync(string host, int port, string? key, NetRequest request)
    {
        request.AccessKey = key;
        await using var client = await NetClient.ConnectAsync(host, port);
        var response = await client.SendAsync(request);
        Render(response);
        return response.Ok ? 0 : 1;
    }

    private static async Task<int> CalcAsync(string host, int port, string? key, List<string> args)
    {
        if (args.Count < 2)
        {
            PrintError("Usage : IPMaster.Client --calc <adresse> <préfixe> [--host IP] [--port 9000]");
            return 1;
        }

        if (!int.TryParse(args[1], out var prefix))
        {
            PrintError("Le préfixe doit être un nombre entre 0 et 32.");
            return 1;
        }

        return await OneShotAsync(host, port, key, new NetRequest
        {
            Type = NetCommands.Calc,
            Ip = args[0],
            Prefix = prefix
        });
    }

    private static async Task<int> ProjectCommandAsync(
        string host, int port, string? key, List<string> args, string command)
    {
        if (args.Count < 1 || !int.TryParse(args[0], out var projectId))
        {
            PrintError($"Usage : IPMaster.Client --{command.ToLowerInvariant()} <projectId> [--host IP] [--port 9000]");
            return 1;
        }

        return await OneShotAsync(host, port, key, new NetRequest
        {
            Type = command,
            ProjectId = projectId
        });
    }

    private static async Task<int> SelfTestAsync(string host, int port, string? key)
    {
        PrintBanner();
        WriteLine($"  Test complet vers {host}:{port}", Accent);
        WriteLine("", ConsoleColor.White);

        await using var client = await NetClient.ConnectAsync(host, port);
        var passed = await RunSelfTestOnClientAsync(client, key);
        return passed ? 0 : 1;
    }

    private static async Task<bool> RunSelfTestOnClientAsync(NetClient client, string? key)
    {
        var tests = new (string Name, NetRequest Request)[]
        {
            ("PING", new NetRequest { Type = NetCommands.Ping, AccessKey = key }),
            ("INFO", new NetRequest { Type = NetCommands.Info, AccessKey = key }),
            ("STATS", new NetRequest { Type = NetCommands.Stats, AccessKey = key }),
            ("CALC 192.168.1.0/24", new NetRequest { Type = NetCommands.Calc, Ip = "192.168.1.0", Prefix = 24, AccessKey = key }),
            ("PROJECTS", new NetRequest { Type = NetCommands.Projects, AccessKey = key })
        };

        var allOk = true;
        foreach (var (name, request) in tests)
        {
            try
            {
                var response = await client.SendAsync(request);
                if (response.Ok)
                    WriteLine($"  [OK]    {name}", ConsoleColor.Green);
                else
                {
                    allOk = false;
                    WriteLine($"  [ÉCHEC] {name} : {response.Error}", ConsoleColor.Red);
                }
            }
            catch (Exception ex)
            {
                allOk = false;
                WriteLine($"  [ÉCHEC] {name} : {ex.Message}", ConsoleColor.Red);
            }
        }

        WriteLine("", ConsoleColor.White);
        if (allOk) WriteLine("  Tous les échanges client/serveur fonctionnent.", ConsoleColor.Green);
        else WriteLine("  Certains tests ont échoué. Consultez les messages ci-dessus.", ConsoleColor.Red);
        return allOk;
    }

    // ------------------------------------------------------------ rendering

    private static async Task ShowAsync(NetClient client, NetRequest request)
    {
        var response = await client.SendAsync(request);
        Render(response);
    }

    private static async Task AskAndShowCalcAsync(NetClient client, string? key)
    {
        var ip = Prompt("Adresse IPv4", "192.168.1.0");
        var prefixText = Prompt("Préfixe CIDR (ou masque)", "24");
        var request = new NetRequest { Type = NetCommands.Calc, Ip = ip, AccessKey = key };

        if (int.TryParse(prefixText, out var prefix)) request.Prefix = prefix;
        else request.Mask = prefixText;

        await ShowAsync(client, request);
    }

    private static async Task AskProjectAndShowAsync(NetClient client, string? key, string command)
    {
        var idText = Prompt("Identifiant du projet", "1");
        if (!int.TryParse(idText, out var id))
        {
            PrintError("Identifiant invalide.");
            return;
        }

        await ShowAsync(client, new NetRequest { Type = command, ProjectId = id, AccessKey = key });
    }

    private static void Render(NetResponse response)
    {
        WriteLine("", ConsoleColor.White);
        if (!response.Ok)
        {
            PrintError(response.Error ?? "Le serveur a renvoyé une erreur.");
            return;
        }

        if (!string.IsNullOrWhiteSpace(response.Message))
            WriteLine("  " + response.Message, ConsoleColor.Green);

        if (response.Data is null)
        {
            WriteLine("  (aucune donnée)", ConsoleColor.DarkGray);
            return;
        }

        switch (response.Command?.ToUpperInvariant())
        {
            case NetCommands.Info:
            {
                var info = TryRead<ServerInfoDto>(response);
                if (info == null) break;
                WriteLine("", ConsoleColor.White);
                WriteLine("  Informations du serveur", Accent);
                WriteRow("Application", $"{info.Application} {info.Version}");
                WriteRow("Machine", info.MachineName);
                WriteRow("Système", info.OperatingSystem);
                WriteRow("HTTP", $"port {info.HttpPort} – {info.HttpUrl}");
                WriteRow("TCP", $"port {info.TcpPort} – {(info.TcpRunning ? "en écoute" : "arrêté")}");
                WriteRow("Adresses LAN", string.Join(", ", info.LocalAddresses));
                WriteRow("Clients connectés", info.ConnectedClients.ToString());
                WriteRow("Démarré le", info.StartedAt.ToString("dd/MM/yyyy HH:mm:ss"));
                return;
            }
            case NetCommands.Stats:
            {
                var stats = TryRead<StatsDto>(response);
                if (stats == null) break;
                WriteLine("", ConsoleColor.White);
                WriteLine("  Tableau de bord du serveur", Accent);
                WriteTable(
                    new[] { "Projets", "Sous-réseaux", "Équipements", "Adresses IP distinctes" },
                    new[] { new[] { stats.Projects.ToString(), stats.Subnets.ToString(), stats.Devices.ToString(), stats.DistinctIps.ToString() } });
                return;
            }
            case NetCommands.Calc:
            {
                var calc = TryRead<CalcResultDto>(response);
                if (calc == null) break;
                WriteLine("", ConsoleColor.White);
                WriteLine($"  Calcul IPv4 – {calc.InputAddress}/{calc.Prefix}", Accent);
                WriteRow("Masque", calc.Mask);
                WriteRow("Adresse réseau", calc.Network);
                WriteRow("Broadcast", calc.Broadcast);
                WriteRow("Première utilisable", calc.FirstUsable);
                WriteRow("Dernière utilisable", calc.LastUsable);
                WriteRow("Adresses totales", calc.TotalAddresses.ToString("N0"));
                WriteRow("Hôtes utilisables", calc.UsableHosts.ToString("N0"));
                if (!string.IsNullOrWhiteSpace(calc.Note)) WriteRow("Remarque", calc.Note);
                return;
            }
            case NetCommands.Projects:
            {
                var projects = TryRead<ProjectsPayload>(response);
                if (projects == null) break;
                WriteLine("", ConsoleColor.White);
                WriteLine($"  Projets enregistrés : {projects.Count}", Accent);
                if (projects.Projects.Count == 0)
                {
                    WriteLine("  Aucun projet. Créez-en un depuis l'interface web.", ConsoleColor.DarkGray);
                    return;
                }

                WriteTable(
                    new[] { "Id", "Nom", "Réseau", "Sous-réseaux", "Équipements" },
                    projects.Projects.Select(p => new[]
                    {
                        p.Id.ToString(), p.Name, p.MainNetwork ?? "—",
                        p.SubnetCount.ToString(), p.DeviceCount.ToString()
                    }));
                return;
            }
            case NetCommands.Subnets:
            {
                var subnets = TryRead<SubnetsPayload>(response);
                if (subnets == null) break;
                WriteLine("", ConsoleColor.White);
                WriteLine($"  Sous-réseaux du projet {subnets.Project} (#{subnets.ProjectId})", Accent);
                if (subnets.Subnets.Count == 0)
                {
                    WriteLine("  Aucun sous-réseau enregistré.", ConsoleColor.DarkGray);
                    return;
                }

                WriteTable(
                    new[] { "Nom", "Réseau", "CIDR", "Masque", "Broadcast", "Hôtes requis" },
                    subnets.Subnets.Select(s => new[]
                    {
                        s.Name, s.NetworkAddress, "/" + s.Prefix, s.Netmask, s.Broadcast, s.HostsRequired.ToString()
                    }));
                return;
            }
            case NetCommands.Devices:
            {
                var devices = TryRead<DevicesPayload>(response);
                if (devices == null) break;
                WriteLine("", ConsoleColor.White);
                WriteLine($"  Équipements du projet {devices.Project} (#{devices.ProjectId})", Accent);
                if (devices.Devices.Count == 0)
                {
                    WriteLine("  Aucun équipement enregistré.", ConsoleColor.DarkGray);
                    return;
                }

                WriteTable(
                    new[] { "Nom", "Adresse IP", "MAC", "Type", "Service", "Sous-réseau", "Statut" },
                    devices.Devices.Select(d => new[]
                    {
                        d.Name, d.IpAddress, d.MacAddress ?? "—", d.DeviceType,
                        d.Department ?? "—", d.Subnet ?? "—", d.Status
                    }));
                return;
            }
        }

        // PING, HELP ou réponse générique : affichage JSON lisible.
        WriteLine("  Données reçues :", ConsoleColor.DarkGray);
        WriteLine("  " + response.Data.Value.ToString(), ConsoleColor.Gray);
    }

    private static T? TryRead<T>(NetResponse response) where T : class
    {
        try
        {
            return response.ReadData<T>();
        }
        catch
        {
            return null;
        }
    }

    private static void WriteTable(string[] headers, IEnumerable<string[]> rows)
    {
        var data = rows.ToList();
        var widths = new int[headers.Length];
        for (var i = 0; i < headers.Length; i++)
        {
            widths[i] = headers[i].Length;
            foreach (var row in data)
                widths[i] = Math.Max(widths[i], (row.ElementAtOrDefault(i) ?? "").Length);
            widths[i] = Math.Min(widths[i], 28);
        }

        var line = "  +" + string.Join("+", widths.Select(w => new string('-', w + 2))) + "+";
        WriteLine(line, ConsoleColor.DarkCyan);
        WriteLine("  |" + string.Join("|", headers.Select((h, i) => " " + Fit(h, widths[i]) + " ")) + "|", Accent);
        WriteLine(line, ConsoleColor.DarkCyan);
        foreach (var row in data)
        {
            WriteLine("  |" + string.Join("|", row.Select((c, i) => " " + Fit(c, widths[Math.Min(i, widths.Length - 1)]) + " ")) + "|", ConsoleColor.Gray);
        }
        WriteLine(line, ConsoleColor.DarkCyan);
        WriteLine($"  {data.Count} ligne(s).", ConsoleColor.DarkGray);
    }

    private static string Fit(string? text, int width)
    {
        text ??= "";
        if (text.Length > width) return text[..Math.Max(0, width - 1)] + "…";
        return text.PadRight(width);
    }

    private static void WriteRow(string label, string value)
    {
        Write("  " + label.PadRight(22), ConsoleColor.DarkGray);
        WriteLine(value, ConsoleColor.White);
    }

    // --------------------------------------------------------------- inputs

    private static string Prompt(string label, string defaultValue)
    {
        Write($"  {label} [{defaultValue}] : ", Accent);
        var value = Console.ReadLine();
        return string.IsNullOrWhiteSpace(value) ? defaultValue : value.Trim();
    }

    private static string? PromptOptional(string label, string? current)
    {
        Write($"  {label}{(string.IsNullOrEmpty(current) ? "" : " [déjà définie]")} : ", Accent);
        var value = Console.ReadLine();
        return string.IsNullOrWhiteSpace(value) ? current : value.Trim();
    }

    private static int PromptPort(int current)
    {
        Write($"  Port TCP [{current}] : ", Accent);
        var value = Console.ReadLine();
        return int.TryParse(value, out var port) && port is >= 1 and <= 65535 ? port : current;
    }

    private static (string Host, int Port, string? Key) ExtractConnection(List<string> tokens)
    {
        var host = "127.0.0.1";
        var port = DefaultPort;
        string? key = null;

        // Options nommées, acceptées à n'importe quelle position.
        for (var i = 0; i < tokens.Count; i++)
        {
            switch (tokens[i])
            {
                case "--host" when i + 1 < tokens.Count:
                    host = tokens[i + 1];
                    tokens.RemoveRange(i, 2);
                    i -= 2;
                    break;
                case "--port" when i + 1 < tokens.Count && int.TryParse(tokens[i + 1], out var p):
                    port = p;
                    tokens.RemoveRange(i, 2);
                    i -= 2;
                    break;
                case "--key" when i + 1 < tokens.Count:
                    key = tokens[i + 1];
                    tokens.RemoveRange(i, 2);
                    i -= 2;
                    break;
            }
        }

        return (host, port, key);
    }

    /// <summary>Lit la forme courte « IP port » (ex. 192.168.1.25 9000) dans les jetons restants.</summary>
    private static void ParseEndpoint(List<string> tokens, ref string host, ref int port)
    {
        if (tokens.Count > 0 && !tokens[0].StartsWith("--", StringComparison.Ordinal) &&
            !int.TryParse(tokens[0], out _))
        {
            host = tokens[0];
            tokens.RemoveAt(0);
        }

        if (tokens.Count > 0 && int.TryParse(tokens[0], out var positionalPort) &&
            positionalPort is >= 1 and <= 65535)
        {
            port = positionalPort;
            tokens.RemoveAt(0);
        }
    }

    // --------------------------------------------------------------- output

    private static void WriteLine(string text, ConsoleColor color)
    {
        // Les couleurs sont un confort : elles ne doivent jamais faire échouer un test
        // lorsque la sortie est redirigée vers un fichier ou un pipeline.
        ConsoleColor? old = null;
        try
        {
            old = Console.ForegroundColor;
            Console.ForegroundColor = color;
        }
        catch (IOException) { }
        catch (PlatformNotSupportedException) { }

        Console.WriteLine(text);

        if (old.HasValue)
        {
            try { Console.ForegroundColor = old.Value; }
            catch (IOException) { }
            catch (PlatformNotSupportedException) { }
        }
    }

    private static void Write(string text, ConsoleColor color)
    {
        ConsoleColor? old = null;
        try
        {
            old = Console.ForegroundColor;
            Console.ForegroundColor = color;
        }
        catch (IOException) { }
        catch (PlatformNotSupportedException) { }

        Console.Write(text);

        if (old.HasValue)
        {
            try { Console.ForegroundColor = old.Value; }
            catch (IOException) { }
            catch (PlatformNotSupportedException) { }
        }
    }

    private static void PrintError(string message) => WriteLine("  [ERREUR] " + message, ConsoleColor.Red);
    private static void PrintSuccess(string message) => WriteLine("  [OK] " + message, ConsoleColor.Green);

    private static void PrintTroubleshooting(string host, int port)
    {
        WriteLine("", ConsoleColor.White);
        WriteLine("  Vérifications :", ConsoleColor.Yellow);
        WriteLine("   1. Le serveur est lancé sur l'autre poste (run-serveur.bat).", ConsoleColor.Gray);
        WriteLine($"   2. L'adresse IP est correcte : {host}", ConsoleColor.Gray);
        WriteLine($"   3. Le port TCP {port} est ouvert dans le pare-feu Windows.", ConsoleColor.Gray);
        WriteLine("   4. Les deux postes sont sur le même réseau Wi-Fi / LAN.", ConsoleColor.Gray);
        WriteLine("   5. La page « Réseau » de l'interface web affiche les adresses du serveur.", ConsoleColor.Gray);
    }

    private static int UnknownCommand(string command)
    {
        PrintError($"Commande inconnue : {command}");
        PrintHelp();
        return 1;
    }

    private static void PrintHelp()
    {
        PrintBanner();
        WriteLine("  UTILISATION", Accent);
        WriteLine("    IPMaster.Client [IP] [PORT]                 Mode interactif", ConsoleColor.White);
        WriteLine("    IPMaster.Client --ping [IP] [PORT]          Vérifier le serveur", ConsoleColor.White);
        WriteLine("    IPMaster.Client --info  [IP] [PORT]          Informations serveur", ConsoleColor.White);
        WriteLine("    IPMaster.Client --stats [IP] [PORT]          Compteurs", ConsoleColor.White);
        WriteLine("    IPMaster.Client --projects [IP] [PORT]       Liste des projets", ConsoleColor.White);
        WriteLine("    IPMaster.Client --calc 192.168.1.0 24        Calcul IPv4", ConsoleColor.White);
        WriteLine("    IPMaster.Client --subnets 1                 Sous-réseaux du projet 1", ConsoleColor.White);
        WriteLine("    IPMaster.Client --devices 1                 Équipements du projet 1", ConsoleColor.White);
        WriteLine("    IPMaster.Client --selftest [IP] [PORT]       Test complet client/serveur", ConsoleColor.White);
        WriteLine("", ConsoleColor.White);
        WriteLine("  OPTIONS", Accent);
        WriteLine("    --host <IP>     Adresse du serveur (défaut : 127.0.0.1)", ConsoleColor.White);
        WriteLine("    --port <PORT>   Port TCP du serveur (défaut : 9000)", ConsoleColor.White);
        WriteLine("    --key <CLÉ>     Clé d'accès si Network:AccessKey est configurée", ConsoleColor.White);
        WriteLine("", ConsoleColor.White);
        WriteLine("  EXEMPLES ENTRE DEUX POSTES", Accent);
        WriteLine("    Poste serveur : run-serveur.bat", ConsoleColor.Gray);
        WriteLine("    Poste client  : run-client.bat 192.168.1.25 9000", ConsoleColor.Gray);
    }
}
