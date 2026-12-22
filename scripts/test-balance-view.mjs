// Exercise the embedded renderer without a browser, game or external packages.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import vm from 'node:vm'

const template=readFileSync(new URL('balance-view.html',import.meta.url),'utf8')
const script=template.split('<script>')[1].split('</script>')[0]
class Element {
  append(child){child.parentNode=this}
  replaceChildren(...options){this.items=options.map(o=>o.value);this.value=this.items[0]}
}
function open(fights){
  const elements={'#controls':new Element(),'#view':new Element(),'#subtitle':new Element()}
  const document={querySelector:id=>elements[id],createElement:()=>new Element()}
  const context={document,Option:class {constructor(label,value){this.value=value}},
    __SUITE__:{version:'test',fights}}
  return vm.runInNewContext(script+'\n;({filters,view,reset})',context,{timeout:2000})
}
function select(ui,key,value){
  const field=ui.filters[key]
  assert.ok(field.items.includes(value))
  field.value=value
  field.onchange()
}
const fight={scope:'Current',mode:'3v3',build:'v1',policy:'native',speed:'Fast',gearSeed:1,
  team:'slime',target:'charge',gear:'peak',other:'peakguard',outcome:'win',rounds:4,seed:1,actions:3}
const mirror={...fight,team:'charge',target:'slime',gear:'peakguard',other:'peak',outcome:'loss'}
const wild={...fight,mode:'Wild',target:'Underworld',other:'',seed:null}
const ui=open([fight,mirror,{...fight,gear:'peakguard',other:'peak',seed:2},wild])
select(ui,'Team','slime')
select(ui,'Gear','peak')
assert.match(ui.view.innerHTML,/Slime \/ Peak<\/td><td>Charge \/ Peak guard<\/td><td>2–0/)
assert.match(ui.view.innerHTML,/won 1 of 2 mirrored fights/)
select(ui,'Team','charge')
select(ui,'Gear','peak')
assert.match(ui.view.innerHTML,/Individual battles \(1\)/)
assert.match(ui.view.innerHTML,/No unique mirrored seed pairs/)
select(ui,'Mode','Wild')
assert.match(ui.view.innerHTML,/Player wins: 1 of 1/)
assert.equal(ui.filters.Region.parentNode.hidden,false)
ui.reset.onclick()
assert.match(ui.view.innerHTML,/Individual battles \(3\)/)
const panel=Array.from({length:8},(_,seed)=>[{...fight,seed},{...mirror,seed}]).flat()
assert.match(open(panel).view.innerHTML,/Review/)
assert.match(open([...panel,{...fight,seed:9}]).view.innerHTML,/Uneven coverage/)
assert.match(open([...panel,{...fight,seed:1}]).view.innerHTML,/won 7 of 14 mirrored fights/)
if(process.argv[2]){
  const {version,fights}=JSON.parse(readFileSync(process.argv[2],'utf8').replace(/^\uFEFF/,''))
  if(process.argv[3]){
    const saved=readFileSync(process.argv[3],'utf8').replaceAll('\r\n','\n')
    const embedded=saved.match(/^const data=(.+)$/m)[1]
    assert.deepEqual(JSON.parse(embedded),{version,fights})
    assert.ok(saved===template.replaceAll('\r\n','\n').replace('__SUITE__',()=>embedded))
  }
  const report=open(fights)
  let count=0
  function visit(keys,rows){
    if(!keys.length){
      assert.ok(report.view.innerHTML.includes('Individual battles ('+rows.length+')'))
      assert.doesNotMatch(report.view.innerHTML,/NaN|undefined|Infinity/)
      count+=rows.length
      return
    }
    const [[field,key],...tail]=keys
    for(const value of new Set(rows.map(r=>r[key]))){
      select(report,field,String(value))
      visit(tail,rows.filter(r=>r[key]===value))
    }
  }
  visit([['Sample','scope'],['Mode','mode'],['Version','build'],['Response AI','policy'],['Speed','speed'],['Gear seed','gearSeed']],fights)
  assert.equal(count,fights.length)
  console.log(count,'saved fights reconciled')
}
console.log('Dashboard checks passed')
