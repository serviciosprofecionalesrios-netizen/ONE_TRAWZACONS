(() => {
    'use strict';
    const form = document.getElementById('hsDocumentUploadForm');
    if (!form || !window.fetch || !window.FormData) return;
    const fileInput = document.getElementById('hsDocumentFile');
    const button = form.querySelector('button[type="submit"]');
    const status = document.getElementById('hsDocumentUploadStatus');
    const preview = document.getElementById('hsDocumentPreviewRegion');
    let uploading = false;
    function notify(message, tone) {
        status.hidden = false;
        status.className = 'alert alert-' + tone;
        status.textContent = message;
    }
    async function upload(event) {
        if (event) event.preventDefault();
        if (uploading) return;
        const file = fileInput.files[0];
        if (!file || file.size === 0 || file.size > 10 * 1024 * 1024) {
            notify('Selecciona un archivo de hasta 10 MB.', 'danger'); return;
        }
        // Capture multipart fields, including the antiforgery token, before disabling inputs.
        const body = new FormData(form);
        uploading = true; fileInput.disabled = true; button.disabled = true;
        notify('Guardando archivo y preparando la vista previa…', 'info');
        try {
            const response = await fetch(form.action, {
                method: 'POST', body, credentials: 'same-origin', cache: 'no-store',
                headers: { 'X-Requested-With': 'XMLHttpRequest', Accept: 'application/json' }
            });
            if (response.redirected || !(response.headers.get('content-type') || '').includes('application/json'))
                throw new Error('No se pudo confirmar la carga. Actualiza la página y comprueba que tu sesión siga abierta.');
            const result = await response.json();
            if (!response.ok || !result.available)
                throw new Error(result.error || 'El archivo no quedó guardado. Intenta nuevamente.');
            preview.replaceChildren();
            if (result.inline) {
                const frame = document.createElement('iframe');
                frame.className = 'hs-document-frame'; frame.title = 'Vista del documento';
                frame.src = result.fileUrl;
                preview.append(frame);
            } else if (result.previewHtml !== null && result.previewHtml !== undefined) {
                const note = document.createElement('p');
                note.className = 'text-muted small'; note.textContent = 'Vista de lectura. Descarga el original para conservar todo el formato y la distribución.';
                const content = document.createElement('div');
                content.className = 'hs-document-preview';
                // Only server-generated, encoded document markup is accepted here.
                content.innerHTML = result.previewHtml;
                preview.append(note, content);
            } else {
                const note = document.createElement('div'); note.className = 'alert alert-info';
                note.textContent = result.previewMessage || 'Archivo guardado. Este formato se puede abrir con Descargar original.';
                preview.append(note);
            }
            document.getElementById('hsDocumentName').textContent = result.fileName;
            const download = document.getElementById('hsDocumentDownload');
            download.href = result.downloadUrl; download.hidden = false;
            document.getElementById('hsDocumentUploadLabel').textContent = 'Reemplazar archivo';
            document.getElementById('hsDocumentUploadPanel').open = false;
            form.reset();
            notify(result.message || 'Archivo guardado correctamente.', 'success');
        } catch (error) {
            notify(error.message || 'No se pudo cargar el documento. Intenta nuevamente.', 'danger');
        } finally {
            uploading = false; fileInput.disabled = false; button.disabled = false;
        }
    }
    form.addEventListener('submit', upload);
    fileInput.addEventListener('change', () => { if (fileInput.files.length) upload(); });
})();
