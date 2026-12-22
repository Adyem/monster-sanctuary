import {Workbook,SpreadsheetFile,FileBlob} from '@oai/artifact-tool'
import fs from 'node:fs/promises'
import assert from 'node:assert/strict'
const data=JSON.parse((await fs.readFile(process.argv[2],'utf8')).replace(/^\uFEFF/,''))
const output=process.argv[3], font='Helvetica Neue'
const w=Workbook.create({defaultFont:font})
const [d,f,p]=['Overview','Battles','Schedule'].map(n=>w.worksheets.add(n))
const write=(s,a,v)=>s.getRange(a).write([v])
function format(s,area,widths){
  const r=s.getRange(area)
  r.format.font={name:font,size:10,color:'#18354B'}
  r.format.rowHeight=19
  r.format.verticalAlignment='center'
  widths.forEach((v,i)=>s.getCell(0,i).format.columnWidth=v)
}
function heading(r){
  r.format.fill='#D8ECEF'
  r.format.font.bold=true
  r.format.horizontalAlignment='center'
  r.format.rowHeight=26
}
function records(s,headers,keys,items,widths){
  const range='A1:'+String.fromCharCode(64+keys.length)+(items.length+1)
  s.getRange(range).values=[headers,...items.map(x=>keys.map(k=>x[k]??null))]
  const t=s.tables.add(range,true,s.name+'Data')
  t.showFilterButton=true
  t.style='TableStyleLight9'
  format(s,range,widths)
  heading(s.getRangeByIndexes(0,0,1,keys.length))
  s.freezePanes.freezeRows(1)
}
records(f,['Version','Scope','Mode','Opener','Opponent or area','Gear','Rival gear','AI','Speed','Battle seed','Gear seed','Outcome','Rounds','Actions','Healing','Shielding','Knockouts','Mana','HP lost','Foe HP lost'],
 'build scope mode team target gear other policy speed seed gearSeed outcome rounds actions healing shielding knockouts mana hpLost enemyHP'.split(' '),data.fights,
 [15,16,13,26,26,17,17,16,13,18,16,15,13,13,14,14,16,13,14,16])
records(p,['Suite','Mode','Team','Gear','Opponent or area','Rival gear','Current','Historical','Probes'],
 'suite mode team gear target other current past probes'.split(' '),data.plan,[23,13,26,17,27,17,14,16,13])
d.showGridLines=false
format(d,'A1:I29',[2,20,14,14,14,14,16,17,16])
write(d,'B2',['Monster Sanctuary battle balance'])
d.getRange('B2').format.font={size:14,name:font,bold:true}
d.getRange('B2:I2').format.borders={bottom:{style:'thin',color:'#94BCC2'}}
d.getRange('B3').values=[['Overview']]
write(d,'B5',['Current build',data.version])
write(d,'B6',['Mode','Wins','Losses','Fights','Win rate','Avg rounds','Over 20','Historical'])
heading(d.getRange('B6:I6'))
const col=c=>'Battles!$'+c+'$2:$'+c+'$'+(data.fights.length+1)
const modes=['6v6','3v3','Wild']
for (const [j,m] of modes.entries()){
 const i=j+7, filter=col('C')+',$B'+i+','+col('B')+',"Current"'
 write(d,'B'+i,[m,...['win','loss'].map(v=>'=COUNTIFS('+filter+','+col('L')+',"'+v+'")'),
 '=C'+i+'+D'+i,'=IF(E'+i+'=0,"n.a.",C'+i+'/E'+i+')',
 '=IF(E'+i+'=0,"n.a.",SUMIFS('+col('M')+','+filter+')/E'+i+')',
 '=COUNTIFS('+filter+','+col('M')+',">20")','=COUNTIFS('+col('C')+',$B'+i+','+col('B')+',"Historical")'])
}
d.getRange('C7:I9').format.horizontalAlignment='right'
d.getRange('F7:F9').setNumberFormat('0.0%')
d.getRange('G7:G9').setNumberFormat('0.0')
write(d,'B11',['Wins and losses refer to the opening team. Wild battles use the player’s perspective.'])
write(d,'B12',['Historical counts exclude experiments. Filter Scope in Battles to inspect either group.'])
write(d,'B27',['Source: completed Randomized Gear battle batches. Blank measurements were not recorded.'])
write(d,'B28',['Schedule counts can overlap across suites. Each row in Battles represents one fight.'])
for(const row of [6,27]){write(d,'A'+row,['x']);d.getRange('A'+row).format.font.color='#A1B8C2'}
const chart=d.charts.add('bar',d.getRange('B6:D9'))
chart.setPosition('B14','I25')
chart.title='Current wins and losses by mode'
chart.titleTextStyle.typeface=font
chart.legend={position:'top',textStyle:{typeface:font}}
chart.apply({titleTextStyle:{fontSize:12},xAxis:{majorGridlines:null,minorGridlines:null},yAxis:{majorGridlines:{fill:'#ECF1F4',width:1}}})
chart.series.items.forEach((s,i)=>s.fill=['#097B77','#C25B39'][i])
w.recalculate()
await (await SpreadsheetFile.exportXlsx(w)).save(output)
const saved=await SpreadsheetFile.importXlsx(await FileBlob.load(output))
const summary=saved.worksheets.getItemAt(0)
assert.equal(summary.name,'Overview')
assert.equal(summary.charts.items[0].series.items.length,2)
for(const [i,m] of modes.entries()){
 const rows=data.fights.filter(r=>r.mode===m&&r.scope==='Current')
 const wins=rows.filter(r=>r.outcome==='win').length
 const cells=summary.getRange('C'+(7+i)+':I'+(7+i))
 assert.ok(cells.formulas[0].every(Boolean))
 const [win,loss,total,rate,avg,long,past]=cells.values[0]
 assert.deepEqual([win,loss,total,long,past],[wins,rows.length-wins,rows.length,rows.filter(r=>r.rounds>20).length,data.fights.filter(r=>r.mode===m&&r.scope==='Historical').length])
 if(rows.length){
   assert.ok(Math.abs(rate-wins/rows.length)<1e-8)
   assert.ok(Math.abs(avg-rows.reduce((n,r)=>n+r.rounds,0)/rows.length)<1e-8)
 }else assert.equal(rate,'n.a.')
}
for(const [i,list] of [[1,data.fights],[2,data.plan]])assert.equal(saved.worksheets.getItemAt(i).getUsedRange().values.length,list.length+1)
if(process.argv.includes('--review')){
 console.log((await saved.inspect({kind:'table',range:'Overview!B6:I9',include:'values,formulas',tableMaxRows:4,tableMaxCols:8,maxChars:450})).ndjson)
 console.log((await saved.inspect({kind:'match',searchTerm:'#REF!|#DIV/0!|#VALUE!|#NAME|#N/A|#NUM!',options:{useRegex:true,maxResults:3}})).ndjson)
 for(const [sheetName,range] of [['Overview','A1:I28'],['Battles','A1:T4'],['Schedule','A1:I4']]){
   const png=await saved.render({sheetName,range,scale:0.87,format:'png'})
   await fs.writeFile(sheetName+'-review.png',new Uint8Array(await png.arrayBuffer()))
 }
 const battle=saved.worksheets.getItemAt(1)
 const index=data.fights.findIndex(r=>r.scope==='Current')
 if(index>=0){
  const cell=summary.getRange('C'+(7+modes.indexOf(data.fights[index].mode)))
  const n=cell.values[0][0],won=data.fights[index].outcome==='win'
  battle.getRange('L'+(index+2)).values=[[won?'loss':'win']]
  saved.recalculate()
  assert.equal(cell.values[0][0],n+(won?-1:1))
 }
}
