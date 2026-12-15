// Owner: Ashraf. Draws the Overview charts from /api/admin/reports/*. Colours come from the CSS variables in site.css,
// so the charts follow light and dark mode like the rest of the prototype.
(function () {
    const root = document.getElementById('overview');
    if (!root || !window.Chart) return;
    const year = root.dataset.year;
    const currentMonth = Number(root.dataset.currentMonth || 0);
    const css = name => getComputedStyle(document.documentElement).getPropertyValue(name).trim();
    const palette = ['--c1', '--c2', '--c3', '--c4', '--k1', '--k2'].map(css);
    const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
    const egp = v => Number(v).toLocaleString(undefined, { maximumFractionDigits: 0 }) + ' EGP';

    Chart.defaults.color = css('--muted');
    Chart.defaults.borderColor = css('--line');
    Chart.defaults.font.family = getComputedStyle(document.body).fontFamily;
    Chart.defaults.maintainAspectRatio = false;
    Chart.defaults.plugins.legend.labels.boxWidth = 12;

    const get = path => fetch('/api/admin/reports/' + path, { headers: { Accept: 'application/json' }, credentials: 'same-origin' })
        .then(r => { if (!r.ok) throw new Error(path + ' ' + r.status); return r.json(); });

    const fail = err => { console.error(err); document.getElementById('overview-error').hidden = false; };

    get('monthly?year=' + year).then(points => {
        new Chart(document.getElementById('ch-monthly'), {
            data: {
                labels: points.map(p => months[p.month - 1]),
                datasets: [
                    {
                        type: 'bar', label: 'Appointments', data: points.map(p => p.count), yAxisID: 'y', borderRadius: 8,
                        backgroundColor: points.map(p => p.month === currentMonth ? palette[0] : css('--bar') || palette[4])
                    },
                    {
                        type: 'line', label: 'Paid revenue (EGP)', data: points.map(p => currentMonth && p.month > currentMonth ? null : p.revenue), yAxisID: 'y1',   // no line into future months
                        borderColor: palette[2], backgroundColor: palette[2], tension: .3, pointRadius: 3
                    }
                ]
            },
            options: {
                interaction: { mode: 'index', intersect: false },
                scales: {
                    y: { beginAtZero: true, title: { display: true, text: 'Appointments' }, ticks: { precision: 0 } },
                    y1: { beginAtZero: true, position: 'right', grid: { drawOnChartArea: false }, title: { display: true, text: 'EGP' } }
                },
                plugins: { tooltip: { callbacks: { label: c => c.dataset.yAxisID === 'y1' ? ' ' + egp(c.parsed.y) : ' ' + c.parsed.y + ' appointments' } } }
            }
        });
    }).catch(fail);

    get('top-specializations?take=5').then(rows => {
        new Chart(document.getElementById('ch-specs'), {
            type: 'doughnut',
            data: { labels: rows.map(r => r.name), datasets: [{ data: rows.map(r => r.count), backgroundColor: palette, borderWidth: 0 }] },
            options: { cutout: '62%', plugins: { legend: { position: 'bottom' } } }
        });
    }).catch(fail);

    get('top-doctors?take=5').then(rows => {
        new Chart(document.getElementById('ch-doctors'), {
            type: 'bar',
            data: { labels: rows.map(r => r.name), datasets: [{ label: 'Appointments', data: rows.map(r => r.count), backgroundColor: palette[0], borderRadius: 8 }] },
            options: { indexAxis: 'y', plugins: { legend: { display: false } }, scales: { x: { beginAtZero: true, ticks: { precision: 0 } } } }
        });
    }).catch(fail);

    get('demographics').then(d => {
        new Chart(document.getElementById('ch-gender'), {
            type: 'doughnut',
            data: { labels: d.gender.map(g => g.name), datasets: [{ data: d.gender.map(g => g.count), backgroundColor: palette, borderWidth: 0 }] },
            options: { cutout: '55%', plugins: { legend: { position: 'right' } } }
        });
        new Chart(document.getElementById('ch-ages'), {
            type: 'bar',
            data: { labels: d.ageBands.map(a => a.name), datasets: [{ label: 'Patients', data: d.ageBands.map(a => a.count), backgroundColor: palette[1], borderRadius: 6 }] },
            options: { plugins: { legend: { display: false } }, scales: { y: { beginAtZero: true, ticks: { precision: 0 } } } }
        });
    }).catch(fail);

    get('revenue?year=' + year).then(r => {
        document.getElementById('rev-paid').textContent = egp(r.paid);
        document.getElementById('rev-pending').textContent = egp(r.pending);
        new Chart(document.getElementById('ch-revenue'), {
            type: 'bar',
            data: { labels: r.bySpecialization.map(x => x.name), datasets: [{ label: 'Paid (EGP)', data: r.bySpecialization.map(x => x.amount), backgroundColor: palette[2], borderRadius: 8 }] },
            options: { plugins: { legend: { display: false }, tooltip: { callbacks: { label: c => ' ' + egp(c.parsed.y) } } }, scales: { y: { beginAtZero: true } } }
        });
    }).catch(fail);
})();
