import {readFileSync} from 'node:fs';
import vm from 'node:vm';
import assert from 'node:assert/strict';
import {test} from 'node:test';

const source=readFileSync(new URL('./web/desktop/host.js',import.meta.url),'utf8').replace(/^import .*;\r?\n/,'');
function page(payload,{path='/results',saved=null,demo=false}={}){
  const elements=new Map();
  function element(){return {hidden:true,children:[],style:{setProperty(){}},replaceChildren(){this.children=[];},append(child){this.children.push(child);}};}
  const get=id=>{if(!elements.has(id))elements.set(id,element());return elements.get(id);};
  const storage=new Map(saved?[['RhythmWand.latestResult',JSON.stringify(saved)]]:[]);
  const params=new URLSearchParams();
  if(payload)params.set('result',JSON.stringify(payload));
  if(demo)params.set('demo','1');
  const context={document:{getElementById:get,createElement:element,querySelectorAll:()=>[]},
    initSongLibrary:()=>({open(){},getSelectedSongId(){return '';}}),
    location:{pathname:path,search:'?'+params},history:{replaceState(){}},
    localStorage:{getItem:key=>storage.get(key)??null,setItem:(key,value)=>storage.set(key,value)},
    URLSearchParams,setInterval(){},fetch:async()=>({json:async()=>({running:false})})};
  vm.runInNewContext(source,context);
  return {get,storage};
}
const player={id:'P1',score:'720.00',totalScore:'1000',rank:'B',maxCombo:12,perfect:8,great:4,good:2,miss:3,completed:true};
test('each selected song and distinct player statistics reach the real results page',()=>{
  for(const title of ["Hedwig's Theme","Harry's Wondrous World",'Christmas at Hogwarts']){
    const {get,storage}=page({songId:title,title:'chart subtitle',mode:'dual',players:[player,{...player,id:'P2',score:'950.00',rank:'S',maxCombo:27,perfect:21}]},{demo:true});
    assert.equal(get('results-song').textContent,title);
    assert.equal(get('results-cover').src,'/music/'+encodeURIComponent(title)+'.jpg');
    assert.equal(get('results').hidden,false);
    const cards=get('results-players').children;
    assert.equal(cards.length,2);
    for(const text of ['720.00','72.00%','>B<','>12<','>8<','>4<','>2<','>3<','>0<'])assert.ok(cards[0].innerHTML.includes(text),text);
    for(const text of ['950.00','95.00%','>S<','>27<','>21<'])assert.ok(cards[1].innerHTML.includes(text),text);
    assert.equal(JSON.parse(storage.get('RhythmWand.latestResult')).songId,title);
  }
});
test('results reopens last real round; no round opens selection instead of fake million points',()=>{
  assert.equal(page(null).get('library').hidden,false);
  const {get}=page(null,{saved:{title:'Christmas at Hogwarts',players:[player]}});
  assert.equal(get('results-song').textContent,'Christmas at Hogwarts');
  assert.match(get('results-players').children[0].innerHTML,/720.00/);
});
test('legacy Unity completion and explicit demo still work, demo does not replace real history',()=>{
  const {get}=page({title:'Legacy chart',players:[{...player,totalScore:undefined,completion:'71.23%'}]},{path:'/pair'});
  assert.match(get('results-players').children[0].innerHTML,/71.23%/);
  const preview=page(null,{demo:true});
  assert.match(preview.get('results-players').children[0].innerHTML,/1000000.00/);
  assert.equal(preview.storage.size,0);
});
