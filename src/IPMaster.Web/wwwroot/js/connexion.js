// ==========================================================================
// IP MASTER – connexion à un serveur par adresse IP + port
// ==========================================================================
(function () {
  "use strict";

  var STORAGE_KEY = "ipmaster.lastServer";

  var form = document.getElementById("connexionForm");
  var status = document.getElementById("cnxStatus");
  var result = document.getElementById("cnxResult");
  var testButton = document.getElementById("testServer");
  var openButton = document.getElementById("openServer");

  function showStatus(kind, message) {
    if (!status) return;
    status.hidden = false;
    status.className = "cnx-status " + kind;
    status.textContent = message;
  }

  function clearStatus() {
    if (!status) return;
    status.hidden = true;
    status.className = "cnx-status";
    status.textContent = "";
    if (result) result.classList.remove("show");
  }

  function readTarget() {
    if (!form) return null;

    var hostInput = document.getElementById("serverHost");
    var portInput = document.getElementById("serverPort");
    var tcpInput = document.getElementById("serverTcpPort");

    var rawHost = (hostInput && hostInput.value ? hostInput.value : "").trim();
    var port = parseInt(portInput && portInput.value ? portInput.value : "", 10);
    var tcp = parseInt(tcpInput && tcpInput.value ? tcpInput.value : "", 10);

    // Accepte « 192.168.1.25 », « 192.168.1.25:5080 » et « http://192.168.1.25:5080/ ».
    rawHost = rawHost.replace(/^[a-z]+:\/\//i, "").replace(/\/.*$/, "").trim();
    if (!rawHost) throw new Error("Saisissez l'adresse IP ou le nom du serveur.");

    if (!rawHost.includes("]") && rawHost.indexOf(":") >= 0) {
      var parts = rawHost.split(":");
      rawHost = parts[0];
      if (parts[1]) port = parseInt(parts[1], 10);
    }

    if (!port || port < 1 || port > 65535) {
      throw new Error("Le port HTTP doit être un nombre entre 1 et 65535.");
    }
    if (tcpInput && tcpInput.value && (!tcp || tcp < 1 || tcp > 65535)) {
      throw new Error("Le port TCP doit être un nombre entre 1 et 65535.");
    }

    return {
      host: rawHost,
      port: port,
      tcp: tcp || null,
      url: "http://" + rawHost + ":" + port
    };
  }

  function remember(target) {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(target));
    } catch (e) {
      // Le stockage local peut être désactivé : ce n'est pas bloquant.
    }
  }

  function fetchJson(url, timeoutMs) {
    var controller = new AbortController();
    var timer = setTimeout(function () { controller.abort(); }, timeoutMs);

    return fetch(url, {
      method: "GET",
      cache: "no-store",
      headers: { "Accept": "application/json" },
      signal: controller.signal
    }).then(function (response) {
      if (!response.ok) {
        throw new Error("Le serveur répond avec le code HTTP " + response.status + ".");
      }
      return response.json();
    }).finally(function () {
      clearTimeout(timer);
    });
  }

  function renderInfo(target, info) {
    if (!result) return;

    var fields = {
      machine: info.machineName || info.application || "—",
      version: (info.application || "IP MASTER") + " " + (info.version || ""),
      tcp: info.tcpPort ? String(info.tcpPort) : "—",
      clients: info.connectedClients != null ? String(info.connectedClients) : "—",
      url: target.url + "/api/ping"
    };

    Object.keys(fields).forEach(function (key) {
      var node = result.querySelector('[data-field="' + key + '"]');
      if (node) node.textContent = fields[key];
    });

    result.classList.add("show");
  }

  function testConnection() {
    var target;
    try {
      target = readTarget();
    } catch (error) {
      showStatus("error", error.message);
      return;
    }

    clearStatus();
    showStatus("loading", "Connexion à " + target.url + "…");
    if (testButton) testButton.disabled = true;

    fetchJson(target.url + "/api/ping", 5000)
      .then(function (ping) {
        if (!ping || !ping.ok) throw new Error("Le serveur a répondu, mais pas comme un serveur IP MASTER.");
        showStatus("ok", "Serveur joignable : " + (ping.message || "PONG") + ".");
        return fetchJson(target.url + "/api/info", 5000).catch(function () { return ping; });
      })
      .then(function (info) {
        renderInfo(target, info || {});
        remember(target);
      })
      .catch(function (error) {
        var reason = error && error.name === "AbortError"
          ? "Délai dépassé (5 s). Le serveur est-il allumé et sur le même réseau ?"
          : (error && error.message ? error.message : "Connexion impossible.");
        showStatus("error", "Échec : " + reason);
        if (result) result.classList.remove("show");
      })
      .finally(function () {
        if (testButton) testButton.disabled = false;
      });
  }

  function openServer() {
    var target;
    try {
      target = readTarget();
    } catch (error) {
      showStatus("error", error.message);
      return;
    }

    remember(target);
    window.location.href = target.url + "/";
  }

  if (form) {
    // Restaure la dernière adresse testée, sauf si l'utilisateur arrive avec l'adresse courante.
    try {
      var saved = JSON.parse(localStorage.getItem(STORAGE_KEY) || "null");
      var defaultHost = form.getAttribute("data-default-host");
      if (saved && saved.host && saved.host !== defaultHost) {
        var hostInput = document.getElementById("serverHost");
        var portInput = document.getElementById("serverPort");
        var tcpInput = document.getElementById("serverTcpPort");
        if (hostInput) hostInput.value = saved.host;
        if (portInput && saved.port) portInput.value = saved.port;
        if (tcpInput && saved.tcp) tcpInput.value = saved.tcp;
      }
    } catch (e) {
      // Valeur locale illisible : on garde les valeurs par défaut.
    }

    form.addEventListener("submit", function (event) {
      event.preventDefault();
      testConnection();
    });
    if (openButton) openButton.addEventListener("click", openServer);

    ["serverHost", "serverPort", "serverTcpPort"].forEach(function (id) {
      var input = document.getElementById(id);
      if (input) input.addEventListener("input", clearStatus);
    });
  }

  // Bouton « Partager l'adresse du serveur » (utile sur téléphone).
  document.addEventListener("click", function (event) {
    var button = event.target.closest("[data-share]");
    if (!button) return;

    var url = button.getAttribute("data-share");
    var title = button.getAttribute("data-share-title") || "IP MASTER";

    if (navigator.share) {
      navigator.share({ title: title, text: "Serveur IP MASTER", url: url }).catch(function () {
        // Partage annulé : rien à faire.
      });
      return;
    }

    if (navigator.clipboard && window.isSecureContext) {
      navigator.clipboard.writeText(url).then(function () {
        var old = button.textContent;
        button.textContent = "Adresse copiée ✔";
        setTimeout(function () { button.textContent = old; }, 1800);
      }).catch(function () {
        window.prompt("Adresse du serveur IP MASTER :", url);
      });
      return;
    }

    window.prompt("Adresse du serveur IP MASTER :", url);
  });
})();
