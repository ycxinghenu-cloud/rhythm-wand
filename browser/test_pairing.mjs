import assert from 'node:assert/strict';
import test from 'node:test';
import {setImmediate as flush} from 'node:timers/promises';
import {pairingNotice, phoneUrl, qrDisplay, watchPairing} from './web/desktop/pair-state.mjs';

function info(origin, state='ready') {
  const players = Object.fromEntries(['P1','P2'].map(player => [
    player, {url: origin+'/phone?token=test&player='+player}
  ]));
  return {lanAvailable:true, tunnel:{state}, players};
}

test('only the ready HTTPS entry for this seat is offered', () => {
  const valid = info('https://first.example');
  assert.equal(phoneUrl(valid,'P1'), valid.players.P1.url);
  for (const state of ['starting','retrying','disabled','unavailable'])
    assert.equal(phoneUrl(info('https://old.example',state),'P1'),'');
  assert.equal(phoneUrl(info('http://127.0.0.1:8766'),'P1'),'');
  assert.equal(phoneUrl({...valid, lanAvailable:false},'P1'),'');
  assert.equal(phoneUrl({...valid, players:{P1:valid.players.P2}},'P1'),'');
  const waiting = info('','retrying');
  waiting.tunnel = {state:'retrying',message:'服务限流，等待重试。',retryInSeconds:23};
  assert.match(pairingNotice(waiting),/限流.*23 秒/);
});

test('hosted rooms require a seat token in the fragment and the configured HTTPS origin', () => {
  const sample = info('https://play.example');
  Object.assign(sample.tunnel, {mode:'hosted', baseUrl:'https://play.example'});
  const good = 'https://play.example/phone?room=aRoom&player=P1#token=private';
  for (const url of [good.replace('play.example','other.example'), good.replace('P1','P2'),
                     good.replace('#token','&token'),good.replace('room=aRoom&','')]) {
    sample.players.P1.url=url;
    assert.equal(phoneUrl(sample,'P1'),'');
  }
  sample.players.P1.url=good;
  assert.equal(phoneUrl(sample,'P1'),good);
});

test('both layouts discard old QR image loads when switching seats or losing the tunnel', () => {
  for (const hasFrame of [true,false]) {
    let current;
    const document = {createElement: () => ({
      ownerDocument:document, replaceWith(node){ current=node; },
      removeAttribute(name){delete this[name];}
    })};
    current = document.createElement('img');
    const frame = hasFrame ? {hidden:true} : undefined;
    const update = qrDisplay(current,frame);
    const visible = () => !(frame || current).hidden;
    const first = info('https://first.example');
    update(first,'P1');
    const old = current;
    update(first,'P2');
    assert.match(current.src,/player=P2/);
    old.onload();
    assert.equal(visible(),false);
    current.onload();
    assert.equal(visible(),true);
    const p2 = current;
    assert.equal(update(null,'P2'),'');
    p2.onload();
    assert.equal(visible(),false);
    assert.equal(current.src,undefined);
    const second = info('https://new.example');
    assert.equal(update(second,'P2'),second.players.P2.url);
    current.onerror();
    assert.equal(visible(),false);
    const failed = current;
    update(second,'P2');
    assert.notEqual(current,failed);
    current.onload();
    assert.equal(visible(),true);
  }
});

test('polls never overlap, service failure clears data, and a closed room ignores late replies', async t => {
  t.mock.timers.enable({apis:['setTimeout']});
  const requests = [];
  t.mock.method(globalThis,'fetch',() => new Promise((resolve,reject) => requests.push({resolve,reject})));
  const displayed=[];
  const stop=watchPairing(data=>displayed.push(data));
  t.mock.timers.tick(1200);
  assert.equal(requests.length,1);
  const first=info('https://first.example');
  requests[0].resolve({ok:true,json:async()=>first});
  await flush();
  t.mock.timers.tick(1000);
  requests[1].reject(new Error('network unavailable'));
  await flush();
  assert.deepEqual(displayed,[first,null]);
  t.mock.timers.tick(1000);
  const second=info('https://new.example');
  requests[2].resolve({ok:true,json:async()=>second});
  await flush();
  t.mock.timers.tick(1000);
  stop();
  requests[3].resolve({ok:true,json:async()=>first});
  await flush();
  t.mock.timers.tick(2000);
  assert.deepEqual(displayed,[first,null,second]);
  assert.equal(requests.length,4);
});
