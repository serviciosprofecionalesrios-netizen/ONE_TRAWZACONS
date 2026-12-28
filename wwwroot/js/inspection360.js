(() => {
    'use strict';
    const data = JSON.parse(document.getElementById('inspection360Data').textContent);
    document.querySelectorAll('input[data-evidence-preview]').forEach(input => {
        const panel = input.closest('.inspection360-evidence-panel');
        const preview = document.getElementById(input.dataset.evidencePreview);
        const error = panel.querySelector('[data-photo-error]');
        const clear = panel.querySelector('[data-clear-photo]');
        const savedPreview = preview.getAttribute('src');
        let previewUrl;
        const reset = () => {
            if (previewUrl) URL.revokeObjectURL(previewUrl);
            previewUrl = undefined;
            if (savedPreview) preview.src = savedPreview;
            else preview.removeAttribute('src');
            preview.hidden = !savedPreview;
            clear.hidden = true;
            error.textContent = '';
        };
        input.addEventListener('change', () => {
            reset();
            const file = input.files[0];
            if (!file) return;
            if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size > 5 * 1024 * 1024) {
                input.value = '';
                error.textContent = 'Selecciona una foto JPG, PNG o WEBP de hasta 5 MB.';
                return;
            }
            previewUrl = URL.createObjectURL(file);
            preview.src = previewUrl;
            preview.hidden = false;
            clear.hidden = false;
        });
        clear.addEventListener('click', () => { input.value = ''; reset(); });
    });
    const equipment = document.querySelector('select#EquipmentCode');
    if (equipment) {
        const company = document.getElementById('Company');
        const equipmentOptions = Array.from(equipment.options).filter(option => option.value);
        const updateHeadPlate = () => {
            const option = equipment.selectedOptions[0];
            document.getElementById('HeadPlate').value = (company.value === 'HOLCIM'
                ? option?.dataset.holcimPlate : option?.dataset.plate) ?? '';
        };
        const filterEquipment = (keepSelection = false) => {
            const selected = keepSelection ? equipment.value : '';
            const options = equipmentOptions.filter(option => company.value &&
                (option.dataset.company === company.value || option.dataset.company === 'HOLCIM/EQUINOX'));
            const placeholder = document.createElement('option');
            placeholder.value = '';
            placeholder.textContent = !company.value ? 'Selecciona primero una empresa' :
                options.length ? 'Selecciona un equipo' : 'No hay equipos para esta empresa';
            equipment.replaceChildren(placeholder, ...options);
            equipment.disabled = !company.value || options.length === 0;
            equipment.value = options.some(option => option.value === selected) ? selected : '';
            updateHeadPlate();
        };
        company.addEventListener('change', () => filterEquipment());
        equipment.addEventListener('change', updateHeadPlate);
        filterEquipment(true);
    }
    const checks = document.getElementById('inspection360Checks');
    const inputs = new Map();
    const failed = new Set(data.failed);
    const passed = new Set((data.passed || []).filter(id => !failed.has(id)));
    const status = document.getElementById('inspection360Status');
    const picker = document.getElementById('inspection360RegionPicker');
    const ids = (zone, indexes) => indexes.map(index => zone + '-' + index);
    const all = zoneId => data.zones.find(zone => zone.Id === zoneId).Items.map((_, index) => zoneId + '-' + index);
    // Keep the original requirement IDs so previously saved inspections remain readable.
    const regions = [
        { id: 1, name: 'Cabina', items: [...all(7), ...all(2)] },
        { id: 2, name: 'Motor', items: [...ids(1, [0, 2, 3, 4]), ...ids(3, [0, 3])] },
        { id: 3, name: 'Lado izquierdo', items: [...ids(1, [1]), ...all(6)] },
        { id: 4, name: 'Lado derecho', items: [...ids(3, [1]), ...ids(4, [0, 1, 2, 3, 4, 5, 6])] },
        { id: 5, name: 'Chasis', items: [...ids(3, [2]), ...ids(4, [2, 3, 4, 5]), ...ids(6, [2, 3, 4, 5, 6])] },
        { id: 6, name: 'Hidráulico', items: ids(4, [7, 8, 9]) },
        { id: 7, name: 'Tolva', items: [...ids(5, [2, 4, 5, 7]), ...ids(6, [6])] },
        { id: 8, name: 'Parte trasera', items: all(5) },
        { id: 9, name: 'Revisión semanal', items: all(8) },
        { id: 10, name: 'EPP', items: all(9) }
    ];
    const labels = new Map(data.zones.flatMap(zone =>
        zone.Items.map((item, index) => [zone.Id + '-' + index, item])));
    const contexts = new Map(data.zones.flatMap(zone =>
        zone.Items.map((item, index) => [zone.Id + '-' + index, zone.Name + ' · ' + item])));
    labels.set('10-0', 'Detecta situaciones inusuales en el equipo');
    contexts.set('10-0', labels.get('10-0'));
    function update() {
        status.textContent = failed.size + ' malo(s) · ' + passed.size + ' bueno(s) · ' +
            (labels.size - failed.size - passed.size) + ' sin revisar.' +
            (failed.size ? ' Debe reparar antes de operar.' : '');
        document.querySelectorAll('[data-region]').forEach(point => {
            const region = regions.find(region => region.id === Number(point.dataset.region));
            const count = region.items.filter(id => failed.has(id)).length;
            point.classList.toggle('has-failure', count > 0);
            const allPassed = region.items.every(id => passed.has(id));
            point.classList.toggle('has-passed', allPassed);
            point.dataset.findings = count > 0 ? 'X ' + count : allPassed ? '✓' : '';
        });
        document.querySelectorAll('[data-region-count]').forEach(badge => {
            const region = regions.find(region => region.id === Number(badge.dataset.regionCount));
            const count = region.items.filter(id => failed.has(id)).length;
            badge.textContent = count > 0 ? String(count) : '';
        });
        document.querySelectorAll('[data-item-state]').forEach(button => {
            const marked = button.dataset.itemState === 'bad' ? failed.has(button.dataset.itemId) : passed.has(button.dataset.itemId);
            button.classList.toggle('is-marked', marked);
            button.setAttribute('aria-pressed', String(marked));
        });
        const summary = document.getElementById('inspection360Findings');
        summary.replaceChildren();
        if (failed.size === 0 && passed.size === 0) {
            summary.textContent = 'Sin requisitos revisados.';
        } else {
            const list = document.createElement('ul');
            for (const [items, mark, state] of [[failed, 'X', 'bad'], [passed, '✓', 'good']]) {
                for (const id of items) {
                    const item = document.createElement('li');
                    item.className = 'inspection360-result-' + state;
                    item.textContent = mark + ' ' + (id === '10-0' && state === 'good' ? 'Sin situaciones inusuales en el equipo' : contexts.get(id));
                    list.append(item);
                }
            }
            summary.append(list);
        }
    }
    function addCheck(id) {
        const fields = {};
        for (const [state, name, values] of [['bad', 'FailedItems', failed], ['good', 'PassedItems', passed]]) {
            const check = document.createElement('input');
            check.type = 'checkbox'; check.name = name; check.value = id;
            check.checked = values.has(id); check.disabled = data.readOnly;
            checks.append(check); fields[state] = check;
        }
        inputs.set(id, fields);
    }
    function setItemState(id, state) {
        if (data.readOnly) return;
        const selected = state === 'bad' ? failed : passed;
        const wasSelected = selected.has(id);
        failed.delete(id); passed.delete(id);
        if (!wasSelected) selected.add(id);
        inputs.get(id).bad.checked = failed.has(id);
        inputs.get(id).good.checked = passed.has(id);
        update();
    }
    function addControls(container, id) {
        const text = document.createElement('span');
        text.className = 'inspection360-item-label'; text.textContent = labels.get(id);
        const controls = document.createElement('span');
        controls.className = 'inspection360-item-controls';
        controls.setAttribute('role', 'group'); controls.setAttribute('aria-label', contexts.get(id));
        for (const [state, caption] of [['bad', 'X · Malo'], ['good', '✓ · Bueno']]) {
            const button = document.createElement('button');
            button.type = 'button'; button.disabled = data.readOnly;
            button.className = 'inspection360-mark inspection360-mark-' + state;
            button.dataset.itemId = id; button.dataset.itemState = state;
            button.textContent = caption;
            button.setAttribute('aria-label', (id === '10-0' ? (state === 'bad' ? 'Situaciones inusuales detectadas' : 'Sin situaciones inusuales') : caption) + ': ' + contexts.get(id));
            button.addEventListener('click', () => setItemState(id, state));
            controls.append(button);
        }
        container.append(text, controls);
    }
    for (const zone of data.zones) {
        zone.Items.forEach((item, index) => addCheck(zone.Id + '-' + index));
    }
    addCheck('10-0');
    document.querySelectorAll('[data-inspection-item]').forEach(container => addControls(container, container.dataset.inspectionItem));
    let selected = 1;
    function showRegion(id) {
        selected = Number(id);
        const region = regions.find(region => region.id === selected);
        picker.value = String(selected);
        document.getElementById('inspection360Zone').textContent = region.name;
        const panel = document.getElementById('inspection360Items'); panel.replaceChildren();
        region.items.forEach(id => {
            const row = document.createElement('div');
            row.className = 'inspection360-check-row'; row.title = contexts.get(id);
            addControls(row, id); panel.append(row);
        });
        update();
        document.querySelectorAll('[data-region]').forEach(button => {
            const active = Number(button.dataset.region) === selected;
            button.classList.toggle('is-selected', active);
            button.setAttribute('aria-pressed', String(active));
        });
    }
    for (const region of regions) {
        const option = document.createElement('option');
        option.value = String(region.id); option.textContent = region.name;
        picker.append(option);
    }
    document.querySelectorAll('[data-region]').forEach(button => button.addEventListener('click', () => {
        showRegion(button.dataset.region);
    }));
    picker.addEventListener('change', () => showRegion(picker.value));
    document.getElementById('inspection360Print').addEventListener('click', () => window.print());
    showRegion(1); update();
})();
