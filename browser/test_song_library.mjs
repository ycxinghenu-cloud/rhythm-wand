import {readFileSync} from 'node:fs';
import assert from 'node:assert/strict';
class Element {
  constructor(){this.dataset={};this.children=[];this.events={};this.attributes={};this.hidden=false;this.paused=true;this.readyState=1;this.currentTime=0;this.duration=200;this.classList={toggle(){}};}
  append(...items){this.children.push(...items);}
  replaceChildren(...items){this.children=items;}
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
elements.get('song-next').click();elements.get('library-back').click();library.open();
assert.equal(elements.get('song-title').textContent,"Harry's Wondrous World");
elements.get('song-prev').click();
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
library.open({history:true,extraSongs:["Old Song"]});
assert.equal(elements.get('library-title').textContent,'战绩查询');
assert.equal(elements.get('record-deck').children.filter(card=>!card.hidden).length,3);
elements.get('song-prev').click();
assert.equal(elements.get('song-title').textContent,'Old Song');
assert.equal(elements.get('preview-toggle').disabled,true);
assert.equal(elements.get('select-song').disabled,false);
assert.equal(elements.get('preview-status').textContent,'旧版曲目暂无试听音频');
elements.get('select-song').click();assert.equal(library.getSelectedSongId(),'Old Song');
library.open({history:true,extraSongs:["Old Song"]});
assert.equal(elements.get('song-title').textContent,'Old Song');
library.open();
assert.equal(elements.get('song-title').textContent,"Hedwig's Theme");
assert.equal(elements.get('library-title').textContent,'曲库与谱面');
assert.equal(elements.get('preview-toggle').disabled,false);
const trialId="Hedwig's Theme - Wide Swing Trial";
library.open({history:true,extraSongs:[trialId]});
assert.equal(elements.get('record-deck').children.length,3);
assert.equal(elements.get('song-title').textContent,"Hedwig's Theme");
elements.get('hedwig-chart-variant').value='wide-swing';elements.get('hedwig-chart-variant').events.change();
assert.equal(elements.get('select-song').textContent,'查看战绩 ↗');
elements.get('select-song').click();assert.equal(library.getSelectedSongId(),trialId);
library.open({history:true});
assert.equal(elements.get('song-audio').src,'/music/hedwig-wide-swing-trial.ogg');
library.open();
assert.equal(elements.get('song-audio').src,"/music/Hedwig's%20Theme.mp3");
library.stop();
console.log('PASS: full charts and Hedwig trial selectable, correct preview/IDs, hidden selection blocked and navigation wraps');
