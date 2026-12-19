/* Prototype-style notification popover (Malak).
   The inbox stays in the header bell; notification preferences remain embedded in My Profile. */
(function () {
  "use strict";

  var root = document.querySelector("[data-notifications]");
  if (!root) return;

  var bell = root.querySelector("[data-bell]");
  var badge = root.querySelector("[data-bell-count]");
  var panel = root.querySelector("[data-notification-panel]");
  var list = root.querySelector("[data-notification-list]");
  var markAllButton = root.querySelector("[data-mark-all-read]");
  var tokenInput = root.querySelector('input[name="__RequestVerificationToken"]');
  var currentCount = 0;
  var isOpen = false;
  var latestItems = [];

  var urls = {
    recent: root.getAttribute("data-recent-url"),
    count: root.getAttribute("data-count-url"),
    markRead: root.getAttribute("data-mark-read-url"),
    markAll: root.getAttribute("data-mark-all-url")
  };

  function setCount(value) {
    currentCount = Math.max(0, Number(value) || 0);
    badge.textContent = currentCount > 99 ? "99+" : String(currentCount);
    badge.hidden = currentCount === 0;
    bell.setAttribute("aria-label", currentCount === 0
      ? "Notifications"
      : "Notifications, " + currentCount + " unread");
  }

  function requestOptions(method, values) {
    var body = new URLSearchParams(values || {});
    if (tokenInput && tokenInput.value) body.set("__RequestVerificationToken", tokenInput.value);
    return {
      method: method,
      credentials: "same-origin",
      headers: { "Accept": "application/json", "Content-Type": "application/x-www-form-urlencoded; charset=UTF-8" },
      body: body.toString()
    };
  }

  function showState(message, isError) {
    list.replaceChildren();
    var state = document.createElement("p");
    state.className = "mc-notifications__state" + (isError ? " is-error" : "");
    state.textContent = message;
    list.appendChild(state);
  }

  function typeLabel(type) {
    if (/Reminder/i.test(type || "")) return "REMINDERS";
    if (/Consultation/i.test(type || "")) return "VIDEO CONSULTATION";
    if (/Appointment/i.test(type || "")) return "APPOINTMENTS";
    if (/Prescription/i.test(type || "")) return "PRESCRIPTIONS";
    if (/Doctor(Approved|Rejected|Suspended)/i.test(type || "")) return "REGISTRATIONS";
    if (/Record/i.test(type || "")) return "MEDICAL RECORDS";
    return "SYSTEM";
  }

  function typeIcon(type) {
    if (/Reminder/i.test(type || "")) return "◷";
    if (/Consultation/i.test(type || "")) return "▶";
    if (/Prescription/i.test(type || "")) return "✚";
    if (/Doctor/i.test(type || "")) return "●";
    if (/Record/i.test(type || "")) return "▤";
    if (/Appointment/i.test(type || "")) return "▦";
    return "•";
  }

  function formatTime(value) {
    var date = value ? new Date(value) : null;
    if (!date || Number.isNaN(date.getTime())) return "";
    var now = new Date();
    var sameDay = date.getFullYear() === now.getFullYear()
      && date.getMonth() === now.getMonth()
      && date.getDate() === now.getDate();
    var yesterday = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1);
    var isYesterday = date.getFullYear() === yesterday.getFullYear()
      && date.getMonth() === yesterday.getMonth()
      && date.getDate() === yesterday.getDate();
    if (sameDay) return new Intl.DateTimeFormat(undefined, { hour: "2-digit", minute: "2-digit" }).format(date);
    if (isYesterday) return "Yesterday";
    return new Intl.DateTimeFormat(undefined, { day: "numeric", month: "short" }).format(date);
  }

  function safeLocalHref(link) {
    if (typeof link !== "string" || link.length === 0 || link.charAt(0) !== "/" || link.indexOf("//") === 0) return null;
    try {
      var parsed = new URL(link, window.location.origin);
      if (parsed.origin !== window.location.origin) return null;
      return parsed.pathname + parsed.search + parsed.hash;
    } catch (_) {
      return null;
    }
  }

  function renderItems(items) {
    latestItems = Array.isArray(items) ? items : [];
    list.replaceChildren();

    if (!latestItems.length) {
      showState("You're all caught up.", false);
      return;
    }

    latestItems.forEach(function (item) {
      var button = document.createElement("button");
      button.type = "button";
      button.className = "mc-notification-item" + (item.isRead ? "" : " is-unread");
      button.dataset.notificationId = String(item.id);
      var localLink = safeLocalHref(item.link);
      if (localLink) button.dataset.notificationLink = localLink;
      button.setAttribute("aria-label", (item.isRead ? "Read: " : "Unread: ") + (item.title || "Notification"));

      var icon = document.createElement("span");
      icon.className = "mc-notification-item__icon";
      icon.setAttribute("aria-hidden", "true");
      icon.textContent = typeIcon(item.type);

      var copy = document.createElement("span");
      copy.className = "mc-notification-item__copy";
      var category = document.createElement("small");
      category.className = "mc-notification-item__type";
      category.textContent = typeLabel(item.type);
      var title = document.createElement("strong");
      title.className = "mc-notification-item__title";
      title.textContent = item.title || "Notification";
      var body = document.createElement("span");
      body.className = "mc-notification-item__body";
      body.textContent = item.body || "";
      copy.append(category, title, body);

      var time = document.createElement("time");
      time.className = "mc-notification-item__time";
      time.dateTime = item.createdAtUtc || "";
      time.textContent = formatTime(item.createdAtUtc);

      button.append(icon, copy, time);
      list.appendChild(button);
    });
  }

  function refreshCount() {
    if (!urls.count) return Promise.resolve();
    return fetch(urls.count, { credentials: "same-origin", headers: { Accept: "application/json" } })
      .then(function (response) { return response.ok ? response.json() : null; })
      .then(function (data) { if (data && typeof data.count === "number") setCount(data.count); })
      .catch(function () { /* Keep the last known count while offline. */ });
  }

  function refreshRecent() {
    if (!urls.recent) return Promise.resolve();
    list.setAttribute("aria-busy", "true");
    if (!latestItems.length) showState("Loading notifications…", false);
    return fetch(urls.recent, { credentials: "same-origin", headers: { Accept: "application/json" } })
      .then(function (response) {
        if (!response.ok) throw new Error("Notifications could not be loaded.");
        return response.json();
      })
      .then(function (data) {
        setCount(data.count);
        renderItems(data.items);
      })
      .catch(function () {
        if (!latestItems.length) showState("Notifications are temporarily unavailable. Try again.", true);
      })
      .finally(function () { list.setAttribute("aria-busy", "false"); });
  }

  function setOpen(open) {
    isOpen = !!open;
    panel.hidden = !isOpen;
    bell.setAttribute("aria-expanded", isOpen ? "true" : "false");
    if (isOpen) refreshRecent();
  }

  function post(url, values) {
    return fetch(url, requestOptions("POST", values))
      .then(function (response) {
        if (!response.ok) throw new Error("The notification action could not be completed.");
        return response.json();
      });
  }

  bell.addEventListener("click", function (event) {
    event.stopPropagation();
    setOpen(!isOpen);
  });

  document.addEventListener("click", function (event) {
    if (isOpen && !root.contains(event.target)) setOpen(false);
  });
  document.addEventListener("keydown", function (event) {
    if (event.key === "Escape" && isOpen) {
      setOpen(false);
      bell.focus();
    }
  });

  list.addEventListener("click", function (event) {
    var itemButton = event.target.closest("[data-notification-id]");
    if (!itemButton) return;
    var id = itemButton.dataset.notificationId;
    var safeLink = safeLocalHref(itemButton.dataset.notificationLink);
    itemButton.disabled = true;
    post(urls.markRead, { id: id })
      .then(function (data) {
        setCount(data.count);
        if (isOpen) refreshRecent();
      })
      .catch(function () {
        // Navigating to the notification's destination matters more than the read receipt; still go there.
        if (!safeLink) showState("Could not update this notification. Please try again.", true);
      })
      .then(function () {
        if (safeLink) window.location.assign(safeLink);
        else itemButton.disabled = false;
      });
  });

  markAllButton.addEventListener("click", function () {
    markAllButton.disabled = true;
    post(urls.markAll, {})
      .then(function (data) {
        setCount(data.count);
        return refreshRecent();
      })
      .catch(function () { showState("Could not mark notifications as read. Please try again.", true); })
      .finally(function () { markAllButton.disabled = false; });
  });

  function toast(title, body, link) {
    var message = body ? title + " — " + body : title;
    var localLink = safeLocalHref(link);
    if (window.MediCareUi && typeof window.MediCareUi.toast === "function") {
      window.MediCareUi.toast(message, { tone: "ok", timeout: 7000, link: localLink, linkTitle: "Open notification" });
    }
  }

  refreshCount();
  window.setInterval(refreshCount, 60000);
  document.addEventListener("visibilitychange", function () { if (!document.hidden) refreshCount(); });

  if (window.signalR) {
    var connection = new window.signalR.HubConnectionBuilder()
      .withUrl("/hubs/notifications")
      .withAutomaticReconnect()
      .build();

    connection.on("notify", function (message) {
      if (!message) return;
      toast(String(message.title || "Notification"), message.body ? String(message.body) : "", message.link);
      refreshCount();
      if (isOpen) refreshRecent();
    });
    connection.onreconnected(function () {
      refreshCount();
      if (isOpen) refreshRecent();
    });
    connection.start().catch(function () { /* Count polling remains available if the hub is offline. */ });
  }
})();
