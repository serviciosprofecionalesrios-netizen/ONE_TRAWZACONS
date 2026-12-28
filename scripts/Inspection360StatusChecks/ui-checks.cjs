'use strict';
// Run the production UI script against a small DOM adapter; no browser dependencies required.
const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const path = require('node:path');
class Element {
    constructor(tag) { this.tag = tag; this.children = []; this.dataset = {}; this.listeners = {}; this.attributes = {}; this.checked = false; this.disabled = false; this.textContent = ''; const names = new Set(); this.classList = { toggle(name, enabled) { if(enabled) names.add(name); else names.delete(name); }, contains(name) { return names.has(name); } }; }
    get options() { return this.children; }
    get selectedOptions() { return this.children.filter(option => option.value === this.value); }
    append(...elements) { this.children.push(...elements); }
    replaceChildren(...elements) { this.children = elements; }
    setAttribute(key,value) { this.attributes[key] = value; }
    addEventListener(event,callback) { (this.listeners[event] ??= []).push(callback); }
    fire(event) { for(const callback of this.listeners[event] || []) callback(); }
    click() { if(!this.disabled) this.fire('click'); }
}
function load({failed = [], passed, readOnly = false, equipmentOptions = null, company = "HOLCIM"} = {}) {
    const elements = new Map();
    const get = id => { if(!elements.has(id)) elements.set(id,new Element('div')); return elements.get(id); };
    const regions = Array.from({length:10},(_,i)=>{const element=new Element('button');element.dataset.region=String(i+1);return element;});
    const unusual = new Element('div');unusual.dataset.inspectionItem='10-0';
    const data={zones:[5,4,4,10,9,8,11,8,6].map((count,i)=>({Id:i+1,Name:'Zona '+(i+1),Items:Array.from({length:count},(_,n)=>'Requisito '+n)})),failed,passed,readOnly};
    get('inspection360Data').textContent=JSON.stringify(data);
    const equipment = equipmentOptions ? get('EquipmentCode') : null;
    if (equipment) {
        get('Company').value = company;
        equipment.children = equipmentOptions.map(item => {
            const option = new Element('option'); option.value = item.code;
            option.dataset = { company:item.company, plate:item.plate, holcimPlate:item.holcimPlate }; return option;
        });
        equipment.value = equipmentOptions[0].code;
    }
    function flatten(node){return [node,...node.children.flatMap(flatten)];}
    const all=()=>[...elements.values(),...regions,unusual].flatMap(flatten);
    const document={getElementById:get,createElement:tag=>new Element(tag),querySelector:selector=>selector === 'select#EquipmentCode' ? equipment : null,querySelectorAll(selector){
        if(selector==='input[data-evidence-preview]')return [];
        if(selector==='[data-region]')return regions;
        if(selector==='[data-region-count]')return [];
        if(selector==='[data-inspection-item]')return [unusual];
        if(selector==='[data-item-state]')return all().filter(element=>element.dataset.itemState);
        throw new Error('Unexpected selector '+selector);
    }};
    vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../../wwwroot/js/inspection360.js'),'utf8'),{document,window:{print(){}},URL}, {filename:'inspection360.js'});
    return {data,get,regions,buttons:()=>document.querySelectorAll('[data-item-state]'),button:(id,state)=>document.querySelectorAll('[data-item-state]').find(element=>element.dataset.itemId===id&&element.dataset.itemState===state),posted:()=>get('inspection360Checks').children.filter(element=>element.checked&&!element.disabled).map(element=>element.name+':'+element.value)};
}
function check(message,callback){callback();console.log('PASS '+message);}
const ui=load();
check('New inspection does not mark any requirements automatically',()=>assert.equal(ui.posted().length,0));
ui.button('7-0','good').click();
check('Good posts PassedItems and displays a check',()=>{assert.deepEqual(ui.posted(),['PassedItems:7-0']);assert.equal(ui.button('7-0','good').attributes['aria-pressed'],'true');});
ui.button('7-0','bad').click();
check('Bad replaces good with a single X',()=>{assert.deepEqual(ui.posted(),['FailedItems:7-0']);assert.equal(ui.button('7-0','good').attributes['aria-pressed'],'false');});
ui.button('7-0','bad').click();
check('Clicking selected state clears the requirement',()=>assert.equal(ui.posted().length,0));
for(const id of [...Array.from({length:11},(_,i)=>'7-'+i),...Array.from({length:4},(_,i)=>'2-'+i)])ui.button(id,'good').click();
check('Sketch is green only after every requirement in the region is good',()=>assert(ui.regions[0].classList.contains('has-passed')));
ui.button('7-0','bad').click();
check('A failure turns the region red and removes its good marker',()=>{assert(ui.regions[0].classList.contains('has-failure'));assert(!ui.regions[0].classList.contains('has-passed'));});
ui.get('inspection360RegionPicker').value='5';ui.get('inspection360RegionPicker').fire('change');ui.button('4-2','good').click();
ui.get('inspection360RegionPicker').value='4';ui.get('inspection360RegionPicker').fire('change');
check('Requirements shared across zones preserve their selected state',()=>assert.equal(ui.button('4-2','good').attributes['aria-pressed'],'true'));
const legacy=load({failed:['7-0']});
check('Legacy inspections retain X and do not acquire implicit good marks',()=>assert.deepEqual(legacy.posted(),['FailedItems:7-0']));
const saved=load({failed:['7-0'],passed:['7-1'],readOnly:true});saved.button('7-0','good').click();
check('Read-only inspections restore both symbols and cannot change them',()=>{assert.equal(saved.button('7-0','bad').attributes['aria-pressed'],'true');assert.equal(saved.button('7-1','good').attributes['aria-pressed'],'true');assert(saved.buttons().every(button=>button.disabled));});
ui.button('10-0','good').click();
check('Unusual situations use the same mutually exclusive state controls',()=>assert(ui.posted().includes('PassedItems:10-0')));

const plates=load({equipmentOptions:[
    {code:'NM348793',company:'HOLCIM',plate:'',holcimPlate:'M348793'},
    {code:'NM348797',company:'HOLCIM',plate:'',holcimPlate:'M348797'},
    {code:'EQ-1',company:'EQUINOX',plate:'M123',holcimPlate:'M123'}
]});
check('Selecting HOLCIM equipment fills physical plate and keeps NM code',()=>{assert.equal(plates.get('HeadPlate').value,'M348793');assert.equal(plates.get('EquipmentCode').value,'NM348793');});
plates.get('EquipmentCode').value='NM348797';plates.get('EquipmentCode').fire('change');
check('Changing HOLCIM equipment updates its corresponding physical plate',()=>assert.equal(plates.get('HeadPlate').value,'M348797'));
plates.get('Company').value='EQUINOX';plates.get('Company').fire('change');
check('Changing company clears the previous HOLCIM plate',()=>assert.equal(plates.get('HeadPlate').value,''));
plates.get('EquipmentCode').value='EQ-1';plates.get('EquipmentCode').fire('change');
check('EQUINOX selection keeps its registered plate',()=>assert.equal(plates.get('HeadPlate').value,'M123'));
