import {readFileSync} from 'node:fs';
import assert from 'node:assert/strict';
class Element {
  constructor(){this.dataset={};this.children=[];this.events={};this.attributes={};this.hidden=false;this.paused=true;this.readyState=1;this.currentTime=0;this.duration=200;this.classList={toggle(){}};}
  append(...items){this.children.push(...items);}
  setAttribute(key,value){this.attributes[key]=value;}
  addEventListener(event,callback){this.events[event]=callback;}
  click(){this.events.click?.();}
  pause(){this.paused=true;}
  async play(){this.paused=false;}
  focus(){}
}
const elements=new Map();
globalThis.window={};
globalThis.document={getElementById(id){if(!elements.has(id))elements.set(id,new Element());return elements.get(id);},
  createElement(){return new Element();},addEventListener(){}};
const source=readFileSync(new URL('./web/desktop/song-library.js',import.meta.url),'utf8');
const {initSongLibrary}=await import('data:text/javascript;base64,'+Buffer.from(source).toString('base64'));
let selections=0;
const library=initSongLibrary({onCancel(){},onSelect(){selections++;}});
library.open();assert.equal(elements.get('select-song').disabled,false);
elements.get('select-song').click();assert.equal(library.getSelectedSongId(),"Hedwig's Theme");
library.open();elements.get('song-next').click();
assert.equal(elements.get('song-title').textContent,"Harry's Wondrous World");
assert.equal(elements.get('select-song').disabled,false);
elements.get('select-song').click();assert.equal(library.getSelectedSongId(),"Harry's Wondrous World");
assert.equal(selections,2);
library.open();elements.get('song-next').click();
assert.equal(elements.get('song-title').textContent,'Christmas at Hogwarts');
assert.equal(elements.get('select-song').disabled,false);
elements.get('select-song').click();assert.equal(selections,3);
assert.equal(library.getSelectedSongId(),'Christmas at Hogwarts');
elements.get('select-song').click();assert.equal(selections,3); // hidden library cannot select again
library.open();elements.get('song-next').click();
assert.equal(elements.get('song-title').textContent,"Hedwig's Theme");
assert.equal(elements.get('song-audio').src,"/music/Hedwig's%20Theme.mp3");
assert.equal(elements.get('hedwig-variant-control').hidden,false);
elements.get('hedwig-chart-variant').value='wide-swing';
elements.get('hedwig-chart-variant').events.change();
assert.equal(elements.get('song-audio').src,'/music/hedwig-wide-swing-trial.ogg');
assert.match(elements.get('select-song').textContent,/试玩/);
elements.get('select-song').click();
assert.equal(library.getSelectedSongId(),"Hedwig's Theme - Wide Swing Trial");
library.open();elements.get('song-next').click();
assert.equal(elements.get('hedwig-variant-control').hidden,true);
elements.get('select-song').click();assert.equal(library.getSelectedSongId(),"Harry's Wondrous World");
library.open();elements.get('song-prev').click();
elements.get('hedwig-chart-variant').value='full';elements.get('hedwig-chart-variant').events.change();
assert.equal(elements.get('song-audio').src,"/music/Hedwig's%20Theme.mp3");
elements.get('select-song').click();assert.equal(library.getSelectedSongId(),"Hedwig's Theme");
library.stop();
console.log('PASS: full charts and Hedwig trial selectable, correct preview/IDs, hidden selection blocked and navigation wraps');
