const vm = require('node:vm');
const fs = require('node:fs');
const assert = require('node:assert/strict');
async function run(result, ok = true) {
    const nodes = {};
    for (const id of ['hsDocumentUploadForm','hsDocumentFile','hsDocumentUploadStatus','hsDocumentPreviewRegion','hsDocumentName','hsDocumentDownload','hsDocumentUploadLabel','hsDocumentUploadPanel'])
        nodes[id] = { hidden: true, listeners: {}, addEventListener(name, fn) { this.listeners[name] = fn; }, append(...items) { this.children.push(...items); }, replaceChildren() { this.children = []; }, children: ['missing-warning'] };
    const input = nodes.hsDocumentFile;
    input.files = [{size: 100}];
    const button = {};
    nodes.hsDocumentUploadForm.querySelector = () => button;
    nodes.hsDocumentUploadForm.reset = () => { input.files = []; };
    nodes.hsDocumentUploadForm.action = '/Hs/DocumentUpload/5';
    let requests = 0;
    const context = { document: {getElementById: id => nodes[id], createElement: () => ({})}, window: {fetch: true, FormData: true}, FormData: function() { assert.ok(!input.disabled, 'Multipart includes file before input disabled'); }, fetch: async () => { requests++; return {ok, headers: {get: () => 'application/json'}, json: async () => result}; } };
    vm.runInNewContext(fs.readFileSync('wwwroot/js/hs-document-viewer.js','utf8'), context);
    input.listeners.change();
    input.listeners.change();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(requests, 1, 'Selection saves once and blocks duplicate submissions');
    assert.equal(input.disabled, false);
    assert.equal(button.disabled, false);
    return nodes;
}
(async () => {
    const success = await run({available: true, fileName: 'Reporte.docx', previewHtml: '<p>Documento</p>', downloadUrl: '/Hs/DocumentFile/5?download=true'});
    assert.equal(success.hsDocumentPreviewRegion.children[1].innerHTML, '<p>Documento</p>');
    assert.equal(success.hsDocumentDownload.hidden, false);
    assert.equal(success.hsDocumentUploadPanel.open, false);
    assert.equal(success.hsDocumentFile.files.length, 0);
    const failed = await run({error: 'No se recibió el archivo completo.'}, false);
    assert.equal(failed.hsDocumentPreviewRegion.children[0], 'missing-warning');
    assert.equal(failed.hsDocumentFile.files.length, 1);
    assert.match(failed.hsDocumentUploadStatus.textContent, /archivo completo/);
    const pdf = await run({available: true, inline: true, fileUrl: '/Hs/DocumentFile/5', downloadUrl: '/download', fileName: 'Reporte.pdf'});
    assert.equal(pdf.hsDocumentPreviewRegion.children[0].src, '/Hs/DocumentFile/5');
    console.log('PASS automatic selection, multipart capture, immediate Word/PDF preview, duplicate prevention, persistence errors and retry');
})().catch(error => { console.error(error); process.exitCode = 1; });
