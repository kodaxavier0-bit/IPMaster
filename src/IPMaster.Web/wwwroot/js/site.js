// ==========================================================================
// IP MASTER – interactions communes
// ==========================================================================
(function () {
  "use strict";

  // --- Menu latéral sur mobile -------------------------------------------
  var sidebar = document.getElementById("sidebar");
  var backdrop = document.getElementById("backdrop");
  var menuToggle = document.getElementById("menuToggle");

  function openMenu() {
    if (!sidebar) return;
    sidebar.classList.add("open");
    if (backdrop) backdrop.classList.add("show");
    document.body.style.overflow = "hidden";
  }

  function closeMenu() {
    if (!sidebar) return;
    sidebar.classList.remove("open");
    if (backdrop) backdrop.classList.remove("show");
    document.body.style.overflow = "";
  }

  if (menuToggle) menuToggle.addEventListener("click", openMenu);
  if (backdrop) backdrop.addEventListener("click", closeMenu);
  if (sidebar) {
    sidebar.addEventListener("click", function (e) {
      if (e.target.closest("a") && window.innerWidth <= 960) closeMenu();
    });
  }
  document.addEventListener("keydown", function (e) {
    if (e.key === "Escape") closeMenu();
  });

  // --- Confirmation avant suppression : <form data-confirm="message"> -----
  document.addEventListener("submit", function (e) {
    var msg = e.target.getAttribute("data-confirm");
    if (msg && !window.confirm(msg)) e.preventDefault();
  });

  // --- Copie dans le presse-papiers --------------------------------------
  function copyText(text, button) {
    var done = function () {
      var old = button.textContent;
      button.textContent = "Copié ✔";
      setTimeout(function () { button.textContent = old; }, 1600);
    };

    if (navigator.clipboard && window.isSecureContext) {
      navigator.clipboard.writeText(text).then(done).catch(function () { fallback(text, done); });
    } else {
      fallback(text, done);
    }
  }

  function fallback(text, done) {
    var ta = document.createElement("textarea");
    ta.value = text;
    ta.setAttribute("readonly", "");
    ta.style.position = "fixed";
    ta.style.opacity = "0";
    document.body.appendChild(ta);
    ta.select();
    try { document.execCommand("copy"); done(); } catch (e) { /* ignore */ }
    ta.remove();
  }

  document.addEventListener("click", function (e) {
    var btn = e.target.closest("[data-copy], [data-copy-target]");
    if (!btn) return;

    var direct = btn.getAttribute("data-copy");
    if (direct) {
      copyText(direct, btn);
      return;
    }

    var target = document.querySelector(btn.getAttribute("data-copy-target"));
    if (!target) return;
    var lines = Array.from(target.querySelectorAll("tr")).map(function (tr) {
      return Array.from(tr.children).map(function (c) { return c.innerText.trim(); }).join("\t");
    }).join("\n");
    copyText(lines, btn);
  });

  // --- Alertes : fermeture discrète au clic -------------------------------
  document.addEventListener("click", function (e) {
    var alert = e.target.closest(".alert");
    if (alert && alert.getAttribute("role") === "status") {
      alert.style.transition = "opacity .25s ease";
      alert.style.opacity = "0";
      setTimeout(function () { alert.remove(); }, 260);
    }
  });

  // --- Indicateur hors ligne ---------------------------------------------
  function setOnlineState() {
    var chips = document.querySelectorAll(".status-chip");
    chips.forEach(function (chip) {
      chip.classList.toggle("offline", navigator.onLine === false);
      var dot = chip.querySelector(".dot");
      if (dot && navigator.onLine === false) {
        dot.classList.remove("on");
        dot.classList.add("off");
      }
    });
  }
  window.addEventListener("online", setOnlineState);
  window.addEventListener("offline", setOnlineState);
  setOnlineState();

  // --- PWA : installation / cache ----------------------------------------
  if ("serviceWorker" in navigator) {
    window.addEventListener("load", function () {
      navigator.serviceWorker.register("/sw.js").catch(function () {
        // Le service worker est un bonus : l'application fonctionne sans lui.
      });
    });
  }
})();
