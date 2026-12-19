/* MediCare UI kit behaviour (owner: Natalie). Vanilla JS, no dependencies.
   Everything here is progressive enhancement: pages still work, with plainer controls, when it does not run.
   Public API: window.MediCareUi.toast(message, { tone: "ok" | "err", timeout, link }) and window.MediCareUi.confirm(options). */
(function () {
  "use strict";

  var root = document.documentElement;
  var reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

  function qs(selector, scope) { return (scope || document).querySelector(selector); }
  function qsa(selector, scope) { return Array.prototype.slice.call((scope || document).querySelectorAll(selector)); }
  function store(key, value) {
    try { if (value === undefined) return window.sessionStorage.getItem(key); window.sessionStorage.setItem(key, value); } catch (e) { /* storage can be blocked */ }
    return null;
  }

  /* ---- Top bar: the active tab's pill slides from the previous tab ------------------ */
  function initTabs() {
    var tabs = qs(".tabs");
    var active = tabs && qs(".tab.on", tabs);
    if (!tabs || !active) return;

    active.setAttribute("aria-current", "page");
    var dot = qs(".tab-dot", tabs);
    if (!dot) {
      dot = document.createElement("span");
      dot.className = "tab-dot";
      dot.setAttribute("aria-hidden", "true");
      tabs.insertBefore(dot, tabs.firstChild);
    }
    tabs.classList.add("has-dot");

    function place(left, width, animate) {
      dot.classList.toggle("no-anim", !animate);
      dot.style.width = width + "px";
      dot.style.transform = "translateX(" + left + "px)";
    }

    var left = active.offsetLeft;
    var width = active.offsetWidth;
    var previous = null;
    try { previous = JSON.parse(store("mc.tab") || "null"); } catch (e) { previous = null; }

    if (previous && !reduceMotion.matches && (previous.left !== left || previous.width !== width)) {
      place(previous.left, previous.width, false);
      void dot.offsetWidth;                       // commit the start position before animating
      place(left, width, true);
    } else {
      place(left, width, false);
    }
    store("mc.tab", JSON.stringify({ left: left, width: width }));

    // Keep the active tab visible on narrow screens, and re-measure when fonts or the window change.
    if (active.scrollIntoView) active.scrollIntoView({ block: "nearest", inline: "center" });
    function remeasure() {
      var l = active.offsetLeft, w = active.offsetWidth;
      place(l, w, false);
      store("mc.tab", JSON.stringify({ left: l, width: w }));
    }
    window.addEventListener("resize", remeasure);
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(remeasure);
  }

  /* ---- Theme: light or dark, remembered per browser ---------------------------------- */
  function effectiveTheme() {
    var set = root.getAttribute("data-theme");
    if (set === "light" || set === "dark") return set;
    return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  }
  function initTheme() {
    var button = qs("[data-ui-theme-toggle]");
    if (!button) return;
    function sync() {
      var mode = effectiveTheme();
      button.setAttribute("data-mode", mode);
      button.setAttribute("aria-pressed", mode === "dark" ? "true" : "false");
    }
    button.addEventListener("click", function () {
      var next = effectiveTheme() === "dark" ? "light" : "dark";
      root.setAttribute("data-theme", next);
      try { window.localStorage.setItem("mc.theme", next); } catch (e) { /* ignore */ }
      sync();
    });
    sync();
  }

  /* ---- Toast -------------------------------------------------------------------------- */
  function toastHost() {
    var host = qs(".ui-toasts");
    if (!host) {
      host = document.createElement("div");
      host.className = "ui-toasts";
      document.body.appendChild(host);
    }
    return host;
  }
  function safeLocalLink(link) {
    if (typeof link !== "string" || link.length === 0 || link.charAt(0) !== "/" || link.indexOf("//") === 0) return null;
    try {
      var parsed = new URL(link, window.location.origin);
      if (parsed.origin !== window.location.origin) return null;
      return parsed.pathname + parsed.search + parsed.hash;
    } catch (e) {
      return null;
    }
  }
  function toast(message, options) {
    options = options || {};
    var tone = options.tone === "err" ? "err" : "ok";
    var localLink = safeLocalLink(options.link);
    var el = document.createElement("div");
    el.className = "ui-toast ui-toast--" + tone + (localLink ? " ui-toast--clickable" : "");
    el.setAttribute("role", localLink ? "link" : (tone === "err" ? "alert" : "status"));
    if (localLink) {
      el.tabIndex = 0;
      el.title = options.linkTitle || "Open";
    }

    var text = document.createElement("span");
    text.className = "ui-toast__text";
    text.textContent = message;
    var close = document.createElement("button");
    close.type = "button";
    close.setAttribute("aria-label", "Dismiss message");
    close.textContent = "\u00D7";
    el.appendChild(text);
    if (localLink) {
      var cta = document.createElement("span");
      cta.className = "ui-toast__cta";
      cta.setAttribute("aria-hidden", "true");
      cta.textContent = "Open \u2192";
      el.appendChild(cta);
    }
    el.appendChild(close);
    toastHost().appendChild(el);

    var timer = null;
    function dismiss() {
      window.clearTimeout(timer);
      el.classList.add("is-leaving");
      window.setTimeout(function () { if (el.parentNode) el.parentNode.removeChild(el); }, reduceMotion.matches ? 0 : 220);
    }
    function arm() { timer = window.setTimeout(dismiss, options.timeout || (tone === "err" ? 9000 : 4500)); }
    close.addEventListener("click", function (event) { event.stopPropagation(); dismiss(); });
    if (localLink) {
      el.addEventListener("click", function () { window.location.assign(localLink); });
      el.addEventListener("keydown", function (event) {
        if (event.target === close) return;
        if (event.key === "Enter" || event.key === " ") {
          event.preventDefault();
          window.location.assign(localLink);
        }
      });
    }
    el.addEventListener("mouseenter", function () { window.clearTimeout(timer); });
    el.addEventListener("mouseleave", arm);
    el.addEventListener("focusin", function () { window.clearTimeout(timer); });
    el.addEventListener("focusout", arm);
    arm();
    return dismiss;
  }
  // Server messages (TempData alerts) carry data-ui-toast="ok|err": show them as a toast and hide the banner.
  function initServerToasts() {
    qsa("[data-ui-toast]").forEach(function (node) {
      var message = (node.textContent || "").trim();
      if (!message) return;
      toast(message, { tone: node.getAttribute("data-ui-toast") });
      node.classList.add("is-toasted");
    });
  }

  /* ---- Confirm modal: any control with data-ui-confirm asks first --------------------- */
  var pending = null;
  function confirmDialog() { return qs("#ui-confirm"); }
  function openConfirm(options) {
    var dialog = confirmDialog();
    if (!dialog || typeof dialog.showModal !== "function") {
      return window.confirm(options.message || "Are you sure?") ? (options.onConfirm && options.onConfirm(), true) : false;
    }
    qs("#ui-confirm-title", dialog).textContent = options.title || "Are you sure?";
    qs("#ui-confirm-text", dialog).textContent = options.message || "";
    var ok = qs("[data-ui-confirm-ok]", dialog);
    ok.textContent = options.okText || "Confirm";
    ok.className = "btn " + (options.tone === "danger" ? "danger" : "blue");
    pending = options.onConfirm || null;
    dialog.showModal();
    return true;
  }
  function initConfirm() {
    var dialog = confirmDialog();
    if (dialog) {
      qsa("[data-ui-confirm-ok], [data-ui-confirm-cancel]", dialog).forEach(function (button) {
        button.addEventListener("click", function () {
          var run = button.hasAttribute("data-ui-confirm-ok") ? pending : null;
          pending = null;
          dialog.close();
          if (run) run();
        });
      });
      dialog.addEventListener("cancel", function () { pending = null; });
    }
    document.addEventListener("click", function (event) {
      var trigger = event.target.closest && event.target.closest("[data-ui-confirm]");
      if (!trigger || trigger.__uiConfirmed) return;
      event.preventDefault();
      var form = trigger.form || trigger.closest("form");
      openConfirm({
        title: trigger.getAttribute("data-ui-confirm-title"),
        message: trigger.getAttribute("data-ui-confirm"),
        okText: trigger.getAttribute("data-ui-confirm-ok"),
        tone: trigger.getAttribute("data-ui-confirm-tone"),
        onConfirm: function () {
          trigger.__uiConfirmed = true;
          if (trigger.tagName === "A" && trigger.href) { window.location.href = trigger.href; }
          else if (form) { if (form.requestSubmit) form.requestSubmit(trigger.type === "submit" ? trigger : undefined); else form.submit(); }
          else trigger.click();
          trigger.__uiConfirmed = false;
        }
      });
    });
  }

  /* ---- Dialog helpers and the picker panel --------------------------------------------- */
  function initDialogs() {
    document.addEventListener("click", function (event) {
      var target = event.target;
      if (!target.closest) return;

      var opener = target.closest("[data-ui-picker-open]");
      if (opener) {
        var dialog = document.getElementById(opener.getAttribute("data-ui-picker-open"));
        if (dialog && dialog.showModal) dialog.showModal();
        return;
      }
      var closer = target.closest("[data-ui-dialog-close]");
      if (closer) { var d = closer.closest("dialog"); if (d) d.close(); return; }

      var reset = target.closest("[data-ui-picker-reset]");
      if (reset) {
        var panel = reset.closest("dialog");
        var first = panel && qs("input[type=radio]", panel);
        if (first) { first.checked = true; first.dispatchEvent(new Event("change", { bubbles: true })); }
        return;
      }
      if (target.tagName === "DIALOG" && target.classList.contains("ui-modal")) target.close();   // click on the backdrop
    });

    document.addEventListener("change", function (event) {
      var input = event.target;
      if (!input.matches || !input.matches(".ui-picker input[type=radio]")) return;
      var dialog = input.closest("dialog");
      var field = dialog && dialog.closest(".ui-picker-field");
      var value = field && qs("[data-ui-picker-value]", field);
      if (value) value.textContent = input.getAttribute("data-text") || input.value;
      if (dialog && dialog.open) window.setTimeout(function () { dialog.close(); }, reduceMotion.matches ? 0 : 120);
    });
  }

  /* ---- Switch: the visible On/Off text follows the checkbox ------------------------------ */
  function initSwitches() {
    document.addEventListener("change", function (event) {
      var input = event.target;
      if (!input.matches || !input.matches(".ui-switch input")) return;
      var state = qs("[data-ui-switch-state]", input.closest(".ui-switch"));
      if (state) state.textContent = input.checked ? (input.getAttribute("data-on") || "On") : (input.getAttribute("data-off") || "Off");
    });
  }

  /* ---- Forms that reload the page show a busy state while they wait -------------------------- */
  function initBusyForms() {
    qsa("form[data-ui-busy]").forEach(function (form) {
      form.addEventListener("submit", function () {
        var submit = qs("button[type=submit], button:not([type])", form);
        form.setAttribute("aria-busy", "true");
        if (submit && !submit.hasAttribute("data-label")) {
          submit.setAttribute("data-label", submit.textContent);
          submit.textContent = submit.getAttribute("data-busy-text") || "Searching\u2026";
          submit.setAttribute("aria-disabled", "true");
        }
        var targetSelector = form.getAttribute("data-ui-loading-target");
        var loadingTarget = targetSelector && qs(targetSelector);
        if (loadingTarget) loadingTarget.hidden = false;
      });
    });
    window.addEventListener("pageshow", function (event) {   // coming back with the browser's back button
      if (!event.persisted) return;
      qsa("form[data-ui-busy]").forEach(function (form) {
        form.removeAttribute("aria-busy");
        var submit = qs("[data-label]", form);
        if (submit) { submit.textContent = submit.getAttribute("data-label"); submit.removeAttribute("data-label"); submit.removeAttribute("aria-disabled"); }
        var targetSelector = form.getAttribute("data-ui-loading-target");
        var loadingTarget = targetSelector && qs(targetSelector);
        if (loadingTarget) loadingTarget.hidden = true;
      });
    });
  }

  /* ---- Print trigger (used by Prescription print view) -------------------------------------- */
  function initPrintButtons() {
    document.addEventListener("click", function (event) {
      var trigger = event.target.closest && event.target.closest("[data-ui-print]");
      if (trigger) window.print();
    });
  }

  function init() {
    initTabs();
    initTheme();
    initServerToasts();
    initConfirm();
    initDialogs();
    initSwitches();
    initBusyForms();
    initPrintButtons();
  }

  window.MediCareUi = { toast: toast, confirm: openConfirm };
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
})();
