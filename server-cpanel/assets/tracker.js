(function () {
  "use strict";

  var THEME_KEY = "khs_dualsound_theme";

  function applyTheme(theme) {
    if (theme === "dark") {
      document.documentElement.setAttribute("data-theme", "dark");
    } else {
      document.documentElement.removeAttribute("data-theme");
    }
    var btn = document.getElementById("theme-toggle");
    if (btn) {
      btn.setAttribute("aria-pressed", theme === "dark" ? "true" : "false");
    }
  }

  function initTheme() {
    var saved = null;
    try {
      saved = localStorage.getItem(THEME_KEY);
    } catch (e) {}

    if (saved === "dark" || saved === "light") {
      applyTheme(saved);
    } else if (window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches) {
      applyTheme("dark");
    }

    var toggle = document.getElementById("theme-toggle");
    if (toggle) {
      toggle.addEventListener("click", function () {
        var isDark = document.documentElement.getAttribute("data-theme") === "dark";
        var next = isDark ? "light" : "dark";
        applyTheme(next);
        try {
          localStorage.setItem(THEME_KEY, next);
        } catch (e) {}
        sendEvent("theme_toggle", next);
      });
    }
  }

  function getUtm() {
    try {
      var params = new URLSearchParams(window.location.search);
      return {
        utm_source: params.get("utm_source") || "",
        utm_campaign: params.get("utm_campaign") || ""
      };
    } catch (e) {
      return { utm_source: "", utm_campaign: "" };
    }
  }

  function sendEvent(eventName, label, extra) {
    try {
      var payload = JSON.stringify({
        event: eventName,
        label: label || "",
        meta: Object.assign({ path: window.location.pathname }, getUtm(), extra || {})
      });
      if (navigator.sendBeacon) {
        var blob = new Blob([payload], { type: "application/json" });
        navigator.sendBeacon("track.php", blob);
      } else {
        fetch("track.php", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: payload,
          keepalive: true
        }).catch(function () {});
      }
    } catch (e) {}
  }

  function initTrackers() {
    document.addEventListener("click", function (e) {
      var target = e.target && e.target.closest ? e.target.closest("[data-khs-track]") : null;
      if (!target) return;
      var eventName = target.getAttribute("data-khs-track") || "cta_click";
      var label = target.getAttribute("data-khs-label") || "";
      sendEvent(eventName, label);
    });
  }

  function initLiveStats() {
    var nodes = document.querySelectorAll("[data-khs-downloads]");
    if (!nodes.length) return;

    fetch("stats.php", { headers: { Accept: "application/json" } })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (data) {
        if (!data || !data.ok || !data.totals) return;
        var count = Number(data.totals.downloads || 0);
        var wrap = document.getElementById("live-downloads-pill");
        if (count > 0) {
          var formatted = new Intl.NumberFormat("fa-IR").format(count);
          nodes.forEach(function (n) { n.textContent = formatted; });
          if (wrap) wrap.hidden = false;
        }
      })
      .catch(function () {});
  }

  function initCopyHash() {
    var btn = document.getElementById("copy-sha256");
    if (!btn) return;
    btn.addEventListener("click", function () {
      var hash = btn.getAttribute("data-sha256") || "";
      if (!hash) return;
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(hash).then(function () {
          var prev = btn.textContent;
          btn.textContent = "کپی شد ✓";
          sendEvent("copy_sha256", "footer");
          setTimeout(function () {
            btn.textContent = prev;
          }, 2000);
        }).catch(function () {});
      }
    });
  }

  initTheme();
  initTrackers();
  initLiveStats();
  initCopyHash();
})();
