import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';

const desktop = new URL('./web/desktop/', import.meta.url);
const html = readFileSync(new URL('host.html', desktop), 'utf8');
const hostScript = readFileSync(new URL('host.js', desktop), 'utf8').replace(/^import [^\n]+$/gm, '');
const latest = 'RhythmWand.latestResult';
const songs = ["Hedwig's Theme", "Harry's Wondrous World", 'Christmas at Hogwarts'];
const player = {id:'P1', score:'900.00', totalScore:'1000', historicalBest:'900.00', isNewBest:true,
  rank:'S', completion:'90.00%', maxCombo:12, perfect:8, great:4, good:2, miss:3, completed:true};

function page({payload, cached, path='/results', demo=false, selectedSong=songs[1]}={}) {
  function element() {
    return {children:[], hidden:true, classList:{toggle(){}}, style:{setProperty(){}}, setAttribute(){},
      replaceChildren(){this.children=[];}, append(child){this.children.push(child);}};
  }
  const elements = new Map(Array.from(html.matchAll(/\bid="([^"]+)"/g), match => [match[1],element()]));
  const get = id => elements.get(id);
  const storage = new Map(cached ? [[latest, JSON.stringify(cached)]] : []);
  const requests = [];
  const navigation = {};
  const params = new URLSearchParams();
  if (payload) params.set('result', JSON.stringify(payload));
  if (demo) params.set('demo','1');
  const location = {pathname:path, search:'?'+params};
  const context = {
    document:{getElementById:get, createElement:element, querySelectorAll:()=>[]},
    initSongLibrary({onSelect}) {
      navigation.pickSong=onSelect;
      return {open(){}, getSelectedSongId:()=>selectedSong};
    },
    initMapLibrary({onSelect}) {
      navigation.pickMap=onSelect;
      return {open(){}, getSelectedScene:()=>'Chamber'};
    },
    qrDisplay:()=>()=>'', watchPairing:()=>()=>{}, pairingNotice:()=>'',
    URLSearchParams, location, history:{replaceState(){}},
    localStorage:{getItem:key=>storage.get(key)??null,setItem:(key,val)=>storage.set(key,val)},
    fetch:async (url, options)=>{
      requests.push({url, options});
      return {ok:true, json:async()=>({running:false})};
    }
  };
  vm.runInNewContext(hostScript,context,{filename:'host.js'});
  return {get, storage, navigation, requests};
}

test('all three song covers and both sets of Unity statistics reach the results page',()=>{
  for (const songId of songs) {
    const second = {...player,id:'P2',score:'650.00',rank:'A',completion:'65.00%',maxCombo:27,perfect:21,isNewBest:false};
    const payload = {songId,title:'chart subtitle',mode:'dual',players:[player,second]};
    const {get,storage,requests}=page({payload});
    assert.equal(get('results').hidden,false);
    assert.equal(get('results-song').textContent,songId);
    assert.equal(get('results-cover').src,'/music/'+encodeURIComponent(songId)+'.jpg');
    const cards=get('results-players').children;
    assert.equal(cards.length,2);
    for (const text of ['900.00','New Record','90.00%','>S<','>12<','>8<','>4<','>2<','>3<'])
      assert.ok(cards[0].innerHTML.includes(text),text);
    for (const text of ['650.00','65.00%','>A<','>27<','>21<'])
      assert.ok(cards[1].innerHTML.includes(text),text);
    assert.ok(!cards[1].innerHTML.includes('New Record'));
    assert.deepEqual(JSON.parse(storage.get(latest)),payload);
    assert.deepEqual(requests,[]);
  }
});

test('only record-breaking rounds label the current score and show the updated personal best',()=>{
  for (const [score, best, isNewBest] of [
    ['15552.75','15552.75',true],
    ['15552.75','15552.75',false],
    ['7660.13','15552.75',false]
  ]) {
    const payload={songId:songs[2],mode:'single',players:[{...player,score,historicalBest:best,isNewBest}]};
    const card=page({payload}).get('results-players').children[0].innerHTML;
    const scoreRow=card.match(/<div class="result-score">(.*?)<\/div>/)[1];
    assert.ok(scoreRow.includes('>'+score+'<'));
    assert.equal(scoreRow.includes('New Record'),isNewBest);
    assert.ok(card.includes('<div class="result-best-value">'+best+'</div>'));
  }
});

test('cached or linked results from older builds display the updated best',()=>{
  const payload={songId:songs[2],mode:'single',players:[{...player,historicalBest:'840.00'}]};
  for (const source of [{cached:payload},{payload}]) {
    const card=page(source).get('results-players').children[0].innerHTML;
    assert.ok(card.includes('<div class="result-best-value">900.00</div>'));
    assert.ok(!card.includes('840.00'));
  }
});

test('incomplete solo rounds keep the Unity rank and show the early-end status',()=>{
  const partial={...player,rank:'D',completed:false};
  const payload={songId:songs[0],mode:'single',players:[partial]};
  const {get}=page({payload,path:'/pair'});
  const cards=get('results-players').children;
  assert.equal(cards.length,1);
  assert.match(cards[0].innerHTML,/>D</);
  assert.match(cards[0].innerHTML,/提前结束/);
  assert.match(cards[0].innerHTML,/900\.00/);
});

test('the latest real result reopens, while preview and empty history stay distinct',()=>{
  const payload={songId:songs[2],mode:'single',players:[player]};
  assert.equal(page().get('library').hidden,false);
  const {get}=page({cached:payload});
  assert.equal(get('results-song').textContent,songs[2]);
  const demo=page({demo:true,cached:payload});
  assert.match(demo.get('results-players').children[0].innerHTML,/1000000\.00/);
  assert.deepEqual(JSON.parse(demo.storage.get(latest)),payload);
});

test('returning to song selection keeps the current mode and still requires map selection',()=>{
  const payload={songId:songs[0],mode:'single',players:[player]};
  const {get,navigation,requests}=page({payload});
  get('results-select').onclick();
  assert.equal(get('results').hidden,true);
  assert.equal(get('library').hidden,false);
  navigation.pickSong();
  assert.equal(get('map').hidden,false);
  assert.deepEqual(requests,[]);
  navigation.pickMap();
  assert.equal(get('room').hidden,false);
  assert.equal(requests.length,1);
  assert.equal(requests[0].url,'/battle/start');
  assert.deepEqual(JSON.parse(requests[0].options.body),{mode:'single',song:songs[1],scene:'Chamber'});

  const other=page({payload});
  other.get('results-menu').onclick();
  assert.equal(other.get('results').hidden,true);
  assert.equal(other.get('menu').hidden,false);
  assert.deepEqual(other.requests,[]);
});

test('the Hedwig trial shares the album cover and launches with its own chart ID',()=>{
  const trial="Hedwig's Theme - Wide Swing Trial";
  const payload={songId:trial,mode:'single',players:[player]};
  const {get,navigation,requests}=page({payload,selectedSong:trial});
  assert.equal(get('results-song').textContent,'海德薇 · 大幅挥动测试（28秒）');
  assert.equal(get('results-cover').src,'/music/'+encodeURIComponent(songs[0])+'.jpg');
  get('results-select').onclick();
  navigation.pickSong();
  assert.equal(get('map').hidden,false);
  navigation.pickMap();
  assert.deepEqual(JSON.parse(requests[0].options.body),{mode:'single',song:trial,scene:'Chamber'});
});
