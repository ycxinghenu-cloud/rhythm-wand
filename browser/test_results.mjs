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

function page({payload, cached, path='/results', demo=false, records=[], failSave=false, missingHistory=false, holdSave, sharedStorage}={}) {
  function element() {
    return {children:[], attributes:{}, hidden:true, classList:{toggle(){}}, style:{setProperty(){}}, setAttribute(key,value){this.attributes[key]=value;},
      replaceChildren(){this.children=[];}, append(child){this.children.push(child);}};
  }
  const elements = new Map(Array.from(html.matchAll(/\bid="([^"]+)"/g), match => [match[1],element()]));
  const get = id => elements.get(id);
  const storage = sharedStorage ?? new Map(cached ? [[latest, JSON.stringify(cached)]] : []);
  const requests = [];
  const navigation = {selectedSong:songs[1]};
  const params = new URLSearchParams();
  if (payload) params.set('result', JSON.stringify(payload));
  if (demo) params.set('demo','1');
  const location = {pathname:path, search:'?'+params};
  const context = {
    document:{getElementById:get, createElement:element, querySelectorAll:()=>[]},
    initSongLibrary({onSelect}) {
      navigation.pickSong=onSelect;
      return {open(options){navigation.libraryOptions=options;}, getSelectedSongId:()=>navigation.selectedSong};
    },
    initMapLibrary({onSelect}) {
      navigation.pickMap=onSelect;
      return {open(){}, getSelectedScene:()=>'Chamber'};
    },
    qrDisplay:()=>()=>'', watchPairing:()=>()=>{}, pairingNotice:()=>'',
    URLSearchParams, AbortSignal, location, history:{replaceState(){}}, window:{close(){}},
    localStorage:{get length(){return storage.size;}, key:i=>[...storage.keys()][i],
      getItem:key=>storage.get(key)??null,setItem:(key,val)=>storage.set(key,val),removeItem:key=>storage.delete(key)},
    fetch:async (url, options)=>{
      requests.push({url, options});
      if(url==='/history' && missingHistory)return {ok:false,status:404,text:async()=>'404: Not Found'};
      if(url==='/history' && options?.method==='POST'){
        if(holdSave)await holdSave;
        if(failSave)return {ok:false,text:async()=>'磁盘写入失败'};
        const result=JSON.parse(options.body);
        const id=result.resultId||JSON.stringify(result);
        if(!records.some(record=>record.historyId===id))records.push({historyId:id,result});
        return {ok:true};
      }
      if(url==='/history')return {ok:true,json:async()=>records};
      return {ok:true, json:async()=>({running:false})};
    }
  };
  vm.runInNewContext(hostScript,context,{filename:'host.js'});
  return {get, storage, navigation, requests};
}

test('all three song covers and both sets of Unity statistics reach the results page',async()=>{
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
    await new Promise(resolve=>setImmediate(resolve));
    assert.deepEqual(JSON.parse(storage.get(latest)),payload);
    assert.equal(requests[0].url,'/history');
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

test('the latest real result reopens, while preview and empty history stay distinct',async()=>{
  const payload={songId:songs[2],mode:'single',players:[player]};
  const empty=page();
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(empty.get('library').hidden,false);
  const {get}=page({cached:payload});
  assert.equal(get('results-song').textContent,songs[2]);
  const demo=page({demo:true,cached:payload});
  assert.match(demo.get('results-players').children[0].innerHTML,/1000000\.00/);
  assert.deepEqual(JSON.parse(demo.storage.get(latest)),payload);
});

test('returning to song selection keeps the current mode and still requires map selection',async()=>{
  const payload={songId:songs[0],mode:'single',players:[player]};
  const {get,navigation,requests}=page({payload});
  await get('results-select').onclick();
  assert.equal(get('results').hidden,true);
  assert.equal(get('library').hidden,false);
  navigation.pickSong();
  assert.equal(get('map').hidden,false);
  assert.equal(requests.filter(request=>request.url==='/battle/start').length,0);
  navigation.pickMap();
  assert.equal(get('room').hidden,false);
  const launch=requests.find(request=>request.url==='/battle/start');
  assert.ok(launch);
  assert.deepEqual(JSON.parse(launch.options.body),{mode:'single',song:songs[1],scene:'Chamber'});

  const other=page({payload});
  await other.get('results-menu').onclick();
  assert.equal(other.get('results').hidden,true);
  assert.equal(other.get('menu').hidden,false);
  assert.equal(other.requests.filter(request=>request.url==='/battle/start').length,0);
});

test('history migrates the old latest result, shows both players, and sorts each column',async()=>{
  const old={songId:songs[0],mode:'single',players:[{...player,score:'100',rank:'D'}]};
  const records=[
    {historyId:'1',result:{resultId:'1',finishedAt:'2026-01-01T10:00:00Z',songId:songs[0],mode:'dual',
      players:[{...player,score:'1,000.00',rank:'φ'}, {...player,id:'P2',score:'80',rank:'A',completed:false}]}},
    {historyId:'2',result:{resultId:'2',finishedAt:'2026-02-01T10:00:00Z',songId:songs[1],mode:'single',players:[player]}}
  ];
  const {get,navigation,requests}=page({cached:old,path:'/',records});
  await get('history-open').onclick();
  assert.equal(get('library').hidden,false);
  assert.equal(navigation.libraryOptions.history,true);
  navigation.selectedSong=songs[0];navigation.pickSong();
  assert.equal(get('history').hidden,false);
  assert.equal(get('history-song-title').textContent,songs[0]);
  assert.equal(requests.filter(request=>request.url==='/battle/start').length,0);
  const body=get('history-body'),head=get('history-head');
  assert.equal(body.children.length,3);
  assert.equal(get('history-message').hidden,true);
  assert.equal(get('history-message').textContent,'');
  assert.equal(body.children[0].children[1].textContent,'双人');
  assert.equal(body.children[1].children[2].textContent,'P2');
  assert.equal(body.children[1].children[11].textContent,'提前结束');
  assert.equal(body.children[2].children[0].textContent,'未知');
  head.children[0].children[4].children[0].onclick();
  assert.equal(body.children[0].children[4].textContent,'1,000.00');
  head.children[0].children[4].children[0].onclick();
  assert.equal(body.children[0].children[4].textContent,'80');
  head.children[0].children[3].children[0].onclick();
  assert.equal(body.children[0].children[3].textContent,'φ');
  head.children[0].children[3].children[0].onclick();
  assert.equal(body.children[0].children[3].textContent,'D');
  get('history-back').onclick();
  assert.equal(get('library').hidden,false);
  navigation.selectedSong=songs[1];navigation.pickSong();
  assert.equal(body.children.length,1);
  assert.equal(head.children[0].children[0].attributes['aria-sort'],'descending');
  get('history-back').onclick();navigation.selectedSong=songs[2];navigation.pickSong();
  assert.equal(get('history-table-wrap').hidden,true);
  assert.equal(get('history-message').hidden,false);
  assert.equal(get('history-message').textContent,'此曲目暂无战绩');
  get('history-back').onclick();navigation.selectedSong=songs[0];navigation.pickSong();
  assert.equal(get('history-table-wrap').hidden,false);
  get('history-back').onclick();
  assert.equal(navigation.libraryOptions.history,true);
  await get('history-open').onclick();
  assert.equal(records.length,3);
});

test('404 leaves both return buttons usable and keeps each unsaved round across page reloads',async()=>{
  const old={songId:songs[0],mode:'single',players:[player]};
  const storage=new Map([[latest,JSON.stringify(old)]]);
  const rounds=[1,2].map(n=>({resultId:'round-'+n,songId:songs[0],players:[{...player,score:n}]}));
  for(const [index,destination] of ['menu','select'].entries()){
    const result=page({payload:rounds[index],sharedStorage:storage,missingHistory:true});
    await new Promise(resolve=>setImmediate(resolve));
    assert.match(result.get('results-note').textContent,/浏览器留存/);
    result.get('results-'+destination).onclick();
    assert.equal(result.get(destination==='select'?'library':'menu').hidden,false);
  }
  const view=page({path:'/',sharedStorage:storage,missingHistory:true});
  await view.get('history-open').onclick();
  view.navigation.selectedSong=songs[0];view.navigation.pickSong();
  assert.equal(view.get('history-body').children.length,3);
  assert.match(view.get('history-message').textContent,/本浏览器/);
  const records=[];
  const reopened=page({path:'/',sharedStorage:storage,records});
  await reopened.get('history-open').onclick();
  reopened.navigation.selectedSong=songs[0];reopened.navigation.pickSong();
  assert.equal(reopened.get('history-body').children.length,3);
  assert.equal(records.length,3);
  assert.deepEqual([...storage.keys()],[latest]);
});
test('navigation takes effect even before the history request completes',async()=>{
  for(const [button,screen] of [['results-select','library'],['results-menu','menu']]){
    let release;
    const holdSave=new Promise(resolve=>{release=resolve;});
    const result=page({payload:{songId:songs[0],players:[player]},holdSave});
    result.get(button).onclick();
    assert.equal(result.get(screen).hidden,false);
    release();
    await new Promise(resolve=>setImmediate(resolve));
  }
});

test('legacy songs remain selectable in history without entering gameplay',async()=>{
  const records=[{historyId:'legacy',result:{songId:'Old Song',players:[player]}}];
  const {get,navigation,requests}=page({path:'/',records});
  await get('history-open').onclick();
  assert.ok(navigation.libraryOptions.extraSongs.includes('Old Song'));
  navigation.selectedSong='Old Song';navigation.pickSong();
  assert.equal(get('history-song-title').textContent,'Old Song');
  assert.equal(get('history-body').children.length,1);
  assert.equal(get('map').hidden,true);
  assert.equal(requests.filter(request=>request.url==='/battle/start').length,0);
});

test('failed writes do not hide readable archived results or the cached round',async()=>{
  const old={songId:songs[0],players:[player]};
  const records=[{historyId:'archived',result:{...old,resultId:'archived'}}];
  const {get,navigation}=page({cached:old,path:'/',records,failSave:true});
  await get('history-open').onclick();
  navigation.selectedSong=songs[0];navigation.pickSong();
  assert.equal(get('history-body').children.length,2);
  assert.match(get('history-message').textContent,/待补存/);
});

test('Hedwig trial launches and queries its own history independently of the full chart',async()=>{
  const trial="Hedwig's Theme - Wide Swing Trial";
  const payload={resultId:'trial-round',songId:trial,mode:'single',players:[player]};
  const full={resultId:'full-round',songId:songs[0],players:[player]};
  const {get,navigation,requests}=page({payload,records:[{historyId:'full-round',result:full}]});
  assert.equal(get('results-song').textContent,'海德薇 · 大幅挥动测试（28秒）');
  assert.equal(get('results-cover').src,'/music/'+encodeURIComponent(songs[0])+'.jpg');
  await get('results-menu').onclick();
  await get('history-open').onclick();
  navigation.selectedSong=trial;
  navigation.pickSong();
  assert.equal(get('history-body').children.length,1);
  assert.equal(get('history-song-title').textContent,'海德薇 · 大幅挥动测试（28秒）');
  await get('results-select').onclick();
  navigation.pickSong();navigation.pickMap();
  const launch=requests.find(entry=>entry.url==='/battle/start');
  assert.deepEqual(JSON.parse(launch.options.body),{mode:'single',song:trial,scene:'Chamber'});
});
