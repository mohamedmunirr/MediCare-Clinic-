/* In-call prescription panel for the doctor's video consultation room.
   Submits the standalone prescription over fetch so the WebRTC call stays connected. */
(function () {
  "use strict";

  document.addEventListener("DOMContentLoaded", function () {
    var openBtn = document.getElementById("btn-prescribe");
    var panel = document.getElementById("rx-panel");
    var backdrop = document.getElementById("rx-backdrop");
    var closeBtn = document.getElementById("rx-close");
    var cancelBtn = document.getElementById("rx-cancel");
    var form = document.getElementById("rx-form");
    if (!openBtn || !panel || !form) return;

    var list = document.getElementById("rx-med-list");
    var addBtn = document.getElementById("rx-add-med");
    var errorsEl = document.getElementById("rx-errors");
    var successEl = document.getElementById("rx-success");
    var successTitle = document.getElementById("rx-success-title");
    var successMessage = document.getElementById("rx-success-message");
    var detailsLink = document.getElementById("rx-details-link");
    var anotherBtn = document.getElementById("rx-another");
    var saveBtn = document.getElementById("rx-save");
    var saving = false;

    function setOpen(open) {
      panel.hidden = !open;
      if (backdrop) backdrop.hidden = !open;
      openBtn.setAttribute("aria-expanded", open ? "true" : "false");
      if (open) {
        var first = form.querySelector("input:not([type=hidden]), textarea");
        if (first) first.focus();
      } else {
        openBtn.focus();
      }
    }

    openBtn.addEventListener("click", function () { setOpen(true); });
    if (closeBtn) closeBtn.addEventListener("click", function () { setOpen(false); });
    if (cancelBtn) cancelBtn.addEventListener("click", function () { setOpen(false); });
    if (backdrop) backdrop.addEventListener("click", function () { setOpen(false); });
    document.addEventListener("keydown", function (event) {
      if (event.key === "Escape" && !panel.hidden) setOpen(false);
    });

    function buildMedicationRow(index) {
      var row = document.createElement("div");
      row.className = "call-rx-med";
      row.setAttribute("data-rx-med", "");
      row.innerHTML =
        '<div class="call-rx-med-head">' +
          '<span class="eyebrow" data-rx-med-title>Medication #' + (index + 1) + '</span>' +
          '<button type="button" class="call-rx-remove" data-rx-remove>Remove</button>' +
        '</div>' +
        '<div class="call-rx-grid">' +
          '<div><label class="lbl" for="rx-med-' + index + '-name">Medication</label>' +
            '<input class="inp" id="rx-med-' + index + '-name" name="Items[' + index + '].Medication" placeholder="e.g. Atorvastatin" required /></div>' +
          '<div><label class="lbl" for="rx-med-' + index + '-dosage">Dosage</label>' +
            '<input class="inp" id="rx-med-' + index + '-dosage" name="Items[' + index + '].Dosage" placeholder="e.g. 20 mg" required /></div>' +
          '<div><label class="lbl" for="rx-med-' + index + '-freq">Frequency</label>' +
            '<input class="inp" id="rx-med-' + index + '-freq" name="Items[' + index + '].Frequency" placeholder="e.g. Once daily" required /></div>' +
          '<div><label class="lbl" for="rx-med-' + index + '-days">Duration (days)</label>' +
            '<input class="inp" id="rx-med-' + index + '-days" name="Items[' + index + '].DurationDays" type="number" min="1" max="365" value="7" required /></div>' +
        '</div>';
      return row;
    }

    function refreshMedicationRows() {
      var rows = Array.prototype.slice.call(list.querySelectorAll("[data-rx-med]"));
      rows.forEach(function (row, index) {
        var title = row.querySelector("[data-rx-med-title]");
        if (title) title.textContent = "Medication #" + (index + 1);

        var inputs = row.querySelectorAll("input");
        var props = ["Medication", "Dosage", "Frequency", "DurationDays"];
        var slugs = ["name", "dosage", "freq", "days"];
        inputs.forEach(function (input, fieldIndex) {
          if (!props[fieldIndex]) return;
          var oldId = input.id;
          var newId = "rx-med-" + index + "-" + slugs[fieldIndex];
          input.name = "Items[" + index + "]." + props[fieldIndex];
          input.id = newId;
          var label = row.querySelector('label[for="' + oldId + '"]');
          if (label) label.setAttribute("for", newId);
        });

        var remove = row.querySelector("[data-rx-remove]");
        if (remove) remove.hidden = rows.length <= 1;
      });
    }

    if (addBtn) {
      addBtn.addEventListener("click", function () {
        var next = list.querySelectorAll("[data-rx-med]").length;
        list.appendChild(buildMedicationRow(next));
        refreshMedicationRows();
        var added = list.querySelectorAll("[data-rx-med]")[next];
        var firstInput = added && added.querySelector("input");
        if (firstInput) firstInput.focus();
      });
    }

    list.addEventListener("click", function (event) {
      var remove = event.target.closest("[data-rx-remove]");
      if (!remove) return;
      var rows = list.querySelectorAll("[data-rx-med]");
      if (rows.length <= 1) return;
      var row = remove.closest("[data-rx-med]");
      if (row) row.remove();
      refreshMedicationRows();
    });

    function showErrors(data) {
      var messages = data && Array.isArray(data.errors) && data.errors.length
        ? data.errors
        : [data && data.message ? data.message : "Could not save the prescription."];
      errorsEl.replaceChildren();
      var title = document.createElement("b");
      title.textContent = "Please fix the following:";
      errorsEl.appendChild(title);
      var listEl = document.createElement("ul");
      messages.forEach(function (message) {
        var li = document.createElement("li");
        li.textContent = message;
        listEl.appendChild(li);
      });
      errorsEl.appendChild(listEl);
      errorsEl.hidden = false;
    }

    function hideErrors() {
      errorsEl.hidden = true;
      errorsEl.replaceChildren();
    }

    function resetMedicationRows() {
      var rows = Array.prototype.slice.call(list.querySelectorAll("[data-rx-med]"));
      rows.slice(1).forEach(function (row) { row.remove(); });
      if (rows[0]) {
        rows[0].querySelectorAll("input").forEach(function (input) { input.value = input.type === "number" ? "7" : ""; });
      }
      refreshMedicationRows();
    }

    if (anotherBtn) {
      anotherBtn.addEventListener("click", function () {
        form.reset();
        resetMedicationRows();
        successEl.hidden = true;
        form.hidden = false;
        hideErrors();
        var first = form.querySelector("input:not([type=hidden]), textarea");
        if (first) first.focus();
      });
    }

    form.addEventListener("submit", async function (event) {
      event.preventDefault();
      if (saving) return;
      saving = true;
      hideErrors();
      saveBtn.disabled = true;
      saveBtn.textContent = "Saving...";

      try {
        var response = await fetch(form.action, {
          method: "POST",
          body: new FormData(form),
          credentials: "same-origin",
          headers: {
            "X-Requested-With": "XMLHttpRequest",
            "Accept": "application/json"
          }
        });
        var data = {};
        try { data = await response.json(); } catch (_) { data = {}; }

        if (!response.ok || !data.success) {
          showErrors(data);
          return;
        }

        if (successTitle) {
          successTitle.textContent = data.number
            ? "Prescription " + data.number + " saved"
            : "Prescription saved";
        }
        if (successMessage) successMessage.textContent = data.message || "The prescription was saved.";
        if (detailsLink) {
          detailsLink.href = data.detailsUrl || "#";
          detailsLink.hidden = !data.detailsUrl;
        }
        form.hidden = true;
        successEl.hidden = false;
        if (anotherBtn) anotherBtn.focus();
      } catch (_) {
        showErrors({ message: "Could not reach the server. Check your connection and try again." });
      } finally {
        saving = false;
        saveBtn.disabled = false;
        saveBtn.textContent = "Save prescription";
      }
    });

    refreshMedicationRows();
  });
})();
