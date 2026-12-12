(() => {
    'use strict';
    const data = JSON.parse(document.getElementById('inspection360Data').textContent);
    const checks = document.getElementById('inspection360Checks');
    const inputs = new Map();
    const failed = new Set(data.failed);
    const status = document.getElementById('inspection360Status');
    const weeklyY = [24,25.65,27.3,30.55,32.2,33.85,37.1,38.75];
    const eppY = [25.4,27.05,28.7,30.35,32,35.25];
    const itemY = { 1: [50.1,52,55.6,57.4,59.3], 6: [71.9,75.5,77.4,79.2,81.1,83,84.8,86.7] };
    function update() {
        status.textContent = failed.size ? failed.size + ' requisito(s) no cumplen. Debe reparar antes de operar.' : 'Sin requisitos marcados con X.';
        document.querySelectorAll('.inspection360-hotspot').forEach(point => {
            point.classList.toggle('has-failure', [...failed].some(id => id.startsWith(point.dataset.zone + '-')));
        });
    }
    function addCheck(id, label, x, y) {
        const check = document.createElement('input');
        check.type = 'checkbox'; check.name = 'FailedItems'; check.value = id;
        check.className = 'inspection360-check';
        check.style.left = x + '%'; check.style.top = y + '%';
        check.setAttribute('aria-label', 'No cumple · ' + label);
        check.title = label; check.checked = failed.has(id); check.disabled = data.readOnly;
        check.addEventListener('change', () => {
            if (check.checked) failed.add(id); else failed.delete(id);
            update(); showZone(selected);
        });
        checks.append(check); inputs.set(id, check);
    }
    for (const zone of data.zones) {
        zone.Items.forEach((item, index) => addCheck(zone.Id + '-' + index, zone.Name + ' · ' + item,
            zone.X, zone.Id === 8 ? weeklyY[index] : zone.Id === 9 ? eppY[index] : itemY[zone.Id]?.[index] ?? zone.Y + index * zone.Step));
    }
    addCheck('10-0', 'Detecta situaciones inusuales en el equipo', 5.6, 92.5);
    let selected = 1;
    function showZone(id) {
        selected = Number(id);
        const zone = data.zones.find(zone => zone.Id === selected);
        document.getElementById('inspection360Zone').textContent = zone.Id + '. ' + zone.Name;
        const panel = document.getElementById('inspection360Items'); panel.replaceChildren();
        zone.Items.forEach((item,index) => {
            const original = inputs.get(zone.Id + '-' + index);
            const label = document.createElement('label');
            const box = document.createElement('input');
            box.type = 'checkbox'; box.checked = original.checked; box.disabled = data.readOnly;
            box.addEventListener('change', () => { original.checked = box.checked; original.dispatchEvent(new Event('change')); });
            label.append(box, document.createTextNode(item)); panel.append(label);
        });
        document.querySelectorAll('[data-zone]').forEach(button => button.classList.toggle('is-selected', Number(button.dataset.zone) === selected));
    }
    document.querySelectorAll('[data-zone]').forEach(button => button.addEventListener('click', () => showZone(button.dataset.zone)));
    document.getElementById('inspection360Print').addEventListener('click', () => window.print());
    showZone(1); update();
})();
