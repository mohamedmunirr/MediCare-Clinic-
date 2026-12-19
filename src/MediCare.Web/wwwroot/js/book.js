document.addEventListener('DOMContentLoaded', function () {
    var app = document.getElementById('booking-app');
    if (!app) return;

    var slotsUrl = app.dataset.slotsUrl;
    var slotMinutes = parseInt(app.dataset.slotMinutes || '30', 10);
    var prefillStart = app.dataset.prefillStart || '';

    var daysEl = document.getElementById('days');
    var thumbEl = document.getElementById('dthumb');
    var groupsEl = document.getElementById('tgroups');
    var tDateEl = document.getElementById('tdate');
    var tTimeEl = document.getElementById('ttime');
    var startInput = document.getElementById('dlg-start');
    var confirmBtn = document.getElementById('confirm-btn');
    var tkEl = document.getElementById('tk');
    var barsEl = document.getElementById('bars');
    var tkCodeEl = tkEl ? tkEl.querySelector('.tk-code') : null;
    var tkModeEl = document.getElementById('tkmode');
    var tkPayEl = document.getElementById('tkpay');
    var defaultCodeText = tkCodeEl ? tkCodeEl.textContent : '';
    var defaultBtnText = confirmBtn ? confirmBtn.textContent : 'Confirm booking';

    // Keep the live ticket preview in step with the consultation mode and payment method choices.
    var modeLabels = { InPerson: 'In-clinic', Online: 'Online video' };
    var payLabels = { Cash: 'Cash at clinic', Card: 'Card online (demo)', Wallet: 'Wallet online (demo)' };
    function checkedValue(name) {
        var el = document.querySelector('input[name="' + name + '"]:checked');
        return el ? el.value : '';
    }
    function updateChoicesPreview() {
        flipText(tkModeEl, modeLabels[checkedValue('Mode')] || 'In-clinic');
        flipText(tkPayEl, payLabels[checkedValue('PaymentMethod')] || 'Cash at clinic');
    }
    document.querySelectorAll('input[name="Mode"], input[name="PaymentMethod"]').forEach(function (radio) {
        radio.addEventListener('change', updateChoicesPreview);
    });
    updateChoicesPreview();

    // Generate decorative barcode bars
    if (barsEl) {
        var bs = '', seed = 7;
        for (var i = 0; i < 40; i++) {
            seed = (seed * 9301 + 49297) % 233280;
            var w = 2 + Math.floor((seed / 233280) * 3);
            var mr = 1 + Math.floor((seed / 233280) * 3);
            bs += '<i style="width:' + w + 'px;margin-right:' + mr + 'px"></i>';
        }
        barsEl.innerHTML = bs;
    }

    var daysData = [];
    var selectedDayIdx = 0;
    var selectedStartUtc = '';
    var isLockedBooked = false;

    function pad(n) { return n < 10 ? '0' + n : '' + n; }
    function formatTime(d) { return pad(d.getHours()) + ':' + pad(d.getMinutes()); }
    function addMinutes(d, mins) { return new Date(d.getTime() + mins * 60000); }

    function showToast(msg, tone) {
        if (window.MediCareUi && typeof window.MediCareUi.toast === 'function') {
            window.MediCareUi.toast(msg, { tone: tone || 'ok', timeout: 7000 });
        }
    }

    function flipText(el, txt) {
        if (!el || el.textContent === txt) return;
        el.classList.add('out');
        setTimeout(function () {
            el.textContent = txt;
            el.classList.remove('out');
        }, 180);
    }

    function moveThumb() {
        var activeBtn = daysEl.querySelector('.day.sel');
        if (!activeBtn || !thumbEl) return;
        thumbEl.style.opacity = '1';
        thumbEl.style.transform = 'translate(' + activeBtn.offsetLeft + 'px,' + activeBtn.offsetTop + 'px)';
    }

    function resetBookedState() {
        if (!isLockedBooked) return;
        isLockedBooked = false;
        if (tkEl) tkEl.classList.remove('stamped');
        if (tkCodeEl) tkCodeEl.textContent = defaultCodeText;
        if (confirmBtn) confirmBtn.textContent = defaultBtnText;
    }

    function selectSlot(slot) {
        resetBookedState();
        selectedStartUtc = slot.startUtc;
        if (startInput) startInput.value = slot.startUtc;
        if (confirmBtn) {
            confirmBtn.disabled = false;
            confirmBtn.textContent = defaultBtnText;
        }

        var startDt = new Date(slot.start);
        var endDt = slot.end ? new Date(slot.end) : addMinutes(startDt, slotMinutes);
        flipText(tTimeEl, formatTime(startDt) + ' \u2013 ' + formatTime(endDt));
    }

    function clearSlotSelection() {
        selectedStartUtc = '';
        if (startInput) startInput.value = '';
        if (confirmBtn) confirmBtn.disabled = true;
        flipText(tTimeEl, 'Pick a time slot');
    }

    function renderTimesForDay(idx, skipAutoSelect) {
        var day = daysData[idx];
        if (!day) return;

        flipText(tDateEl, day.shortDate);

        if (!day.slots.length) {
            groupsEl.innerHTML = '<div class="it"><div><b>No slots on this day</b><small>Please pick another day above.</small></div></div>';
            if (!skipAutoSelect) clearSlotSelection();
            return;
        }

        var buckets = [
            { label: 'MORNING', items: [] },
            { label: 'AFTERNOON', items: [] },
            { label: 'EVENING', items: [] }
        ];

        day.slots.forEach(function (s) {
            var h = new Date(s.start).getHours();
            if (h < 12) buckets[0].items.push(s);
            else if (h < 16) buckets[1].items.push(s);
            else buckets[2].items.push(s);
        });

        groupsEl.innerHTML = buckets
            .filter(function (b) { return b.items.length > 0; })
            .map(function (b) {
                var btns = b.items.map(function (s) {
                    var dt = new Date(s.start);
                    var isBooked = !s.available;
                    var isSel = !isBooked && s.startUtc === selectedStartUtc;
                    var cls = 'time' + (isBooked ? ' bk' : '') + (isSel ? ' sel' : '');
                    return '<button type="button" class="' + cls + '" data-utc="' + s.startUtc + '"' + (isBooked ? ' disabled' : '') + '>' + formatTime(dt) + '</button>';
                }).join('');
                return '<div class="tgrp"><span class="eyebrow">' + b.label + '</span><div class="times">' + btns + '</div></div>';
            }).join('');

        if (skipAutoSelect) return;

        var match = day.slots.find(function (s) { return s.available && s.startUtc === selectedStartUtc; })
            || day.slots.find(function (s) { return s.available; });

        if (match) {
            selectSlot(match);
            var btn = groupsEl.querySelector('[data-utc="' + match.startUtc + '"]');
            if (btn) btn.classList.add('sel');
        } else {
            clearSlotSelection();
        }
    }

    function renderDays(skipAutoSelect) {
        daysEl.querySelectorAll('.day').forEach(function (b) { b.remove(); });

        daysData.forEach(function (d, idx) {
            var freeCount = d.slots.filter(function (s) { return s.available; }).length;
            var statusLabel = d.slots.length === 0 ? 'off' : (freeCount === 0 ? 'full' : freeCount + ' slots');
            var isOff = freeCount === 0;

            var btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'day' + (isOff ? ' off' : '') + (idx === selectedDayIdx ? ' sel' : '');
            btn.dataset.idx = idx;
            btn.disabled = isOff;
            btn.innerHTML = '<small>' + d.weekday + '</small><b>' + d.dayNum + '</b><em>' + statusLabel + '</em>';
            daysEl.appendChild(btn);
        });

        requestAnimationFrame(moveThumb);
        renderTimesForDay(selectedDayIdx, skipAutoSelect);
    }

    daysEl.addEventListener('click', function (e) {
        var btn = e.target.closest('.day');
        if (!btn || btn.classList.contains('off')) return;
        daysEl.querySelectorAll('.day').forEach(function (b) { b.classList.remove('sel'); });
        btn.classList.add('sel');
        selectedDayIdx = parseInt(btn.dataset.idx, 10);
        moveThumb();
        renderTimesForDay(selectedDayIdx, false);
    });

    groupsEl.addEventListener('click', function (e) {
        var btn = e.target.closest('.time');
        if (!btn || btn.classList.contains('bk')) return;
        groupsEl.querySelectorAll('.time').forEach(function (b) { b.classList.remove('sel'); });
        btn.classList.add('sel');

        var utc = btn.dataset.utc;
        var slot = daysData[selectedDayIdx].slots.find(function (s) { return s.startUtc === utc; });
        if (slot) selectSlot(slot);
    });

    var formEl = document.getElementById('booking-form');
    var submitting = false;
    if (formEl && tkEl) {
        formEl.addEventListener('submit', function (e) {
            var isReschedule = formEl.action.toLowerCase().indexOf('reschedule') > -1;
            if (isReschedule) return; // Keep standard redirect to /Appointments for reschedule

            e.preventDefault();
            if (submitting || isLockedBooked || !selectedStartUtc) return;
            submitting = true;

            if (confirmBtn) {
                confirmBtn.disabled = true;
                confirmBtn.textContent = 'Booking\u2026';
            }

            var formData = new FormData(formEl);

            fetch(formEl.action, {
                method: 'POST',
                body: formData,
                credentials: 'same-origin',
                headers: {
                    'X-Requested-With': 'XMLHttpRequest',
                    'Accept': 'application/json'
                }
            })
                .then(function (res) {
                    return res.json().then(function (data) {
                        return { ok: res.ok, data: data };
                    });
                })
                .then(function (resp) {
                    submitting = false;
                    if (!resp.ok || !resp.data.success) {
                        if (confirmBtn) {
                            confirmBtn.disabled = false;
                            confirmBtn.textContent = defaultBtnText;
                        }
                        showToast((resp.data && resp.data.message) || 'Could not complete booking.', 'err');
                        return;
                    }

                    // Card and wallet bookings go straight to the simulated checkout page.
                    if (resp.data.redirectUrl) {
                        showToast(resp.data.message, 'ok');
                        window.location.href = resp.data.redirectUrl;
                        return;
                    }

                    // Lock ticket on BOOKED state without refreshing the page
                    isLockedBooked = true;
                    tkEl.classList.add('stamped');
                    if (confirmBtn) {
                        confirmBtn.disabled = true;
                        confirmBtn.textContent = 'Booked';
                    }
                    if (tkCodeEl && resp.data.reference) {
                        tkCodeEl.textContent = resp.data.reference;
                    }

                    // Mark booked slot as unavailable in UI immediately
                    var bookedSlot = daysData[selectedDayIdx].slots.find(function (s) { return s.startUtc === selectedStartUtc; });
                    if (bookedSlot) bookedSlot.available = false;
                    selectedStartUtc = '';
                    if (startInput) startInput.value = '';
                    renderDays(true);

                    showToast(resp.data.message, 'ok');
                })
                .catch(function () {
                    submitting = false;
                    if (confirmBtn) {
                        confirmBtn.disabled = false;
                        confirmBtn.textContent = defaultBtnText;
                    }
                    showToast('Network error. Please try again.', 'err');
                });
        });
    }

    window.addEventListener('resize', moveThumb);

    // Build 7-day range starting today and fetch slots from API
    var now = new Date();
    var startRange = new Date(now.getFullYear(), now.getMonth(), now.getDate());
    var endRange = new Date(startRange.getTime() + 7 * 86400000);

    for (var d = 0; d < 7; d++) {
        var cur = new Date(startRange.getTime() + d * 86400000);
        var key = cur.getFullYear() + '-' + pad(cur.getMonth() + 1) + '-' + pad(cur.getDate());
        daysData.push({
            key: key,
            weekday: cur.toLocaleDateString('en-US', { weekday: 'short' }),
            dayNum: cur.getDate(),
            shortDate: cur.toLocaleDateString('en-US', { weekday: 'short', day: 'numeric', month: 'short' }),
            slots: []
        });
    }

    var sep = slotsUrl.indexOf('?') > -1 ? '&' : '?';
    var url = slotsUrl + sep + 'start=' + encodeURIComponent(startRange.toISOString()) + '&end=' + encodeURIComponent(endRange.toISOString());

    fetch(url, { headers: { 'Accept': 'application/json' } })
        .then(function (r) { return r.json(); })
        .then(function (events) {
            (events || []).forEach(function (ev) {
                var p = ev.extendedProps || {};
                var dt = new Date(ev.start);
                var key = dt.getFullYear() + '-' + pad(dt.getMonth() + 1) + '-' + pad(dt.getDate());
                var bucket = daysData.find(function (x) { return x.key === key; });
                if (bucket) {
                    bucket.slots.push({
                        start: ev.start,
                        end: ev.end,
                        startUtc: p.startUtc || ev.start,
                        available: p.available !== false
                    });
                }
            });

            if (prefillStart) {
                selectedStartUtc = prefillStart;
                var preIdx = daysData.findIndex(function (x) {
                    return x.slots.some(function (s) { return s.startUtc === prefillStart; });
                });
                if (preIdx > -1) selectedDayIdx = preIdx;
            } else {
                var firstOpen = daysData.findIndex(function (x) {
                    return x.slots.some(function (s) { return s.available; });
                });
                if (firstOpen > -1) selectedDayIdx = firstOpen;
            }

            renderDays(false);
        })
        .catch(function () {
            groupsEl.innerHTML = '<div class="alert err">Could not load available slots. Please refresh the page.</div>';
        });
});