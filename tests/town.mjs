import assert from 'node:assert/strict'
import fs from 'node:fs'
import vm from 'node:vm'
const html=fs.readFileSync(new URL('../docs/07-县城生态推演.html',import.meta.url),'utf8')
const model=html.split('<script id="town">')[1].split('</script>')[0]
const {town,advance,intervene,balance,network}=vm.runInNewContext(model+'\n;({town,advance,intervene,balance,network})',{Math,Set,Object})
function stats(w){
 const [healthy,latent,zombies,deaths]=[0,1,2,3].map(k=>w.people.filter(p=>p.state===k).length)
 return {healthy,latent,zombies,deaths,kills:w.kills,turns:w.turns,loot:w.loot,gifts:w.gifts}
}
function verify(w){
 const {healthy,latent,zombies,deaths}=stats(w)
 assert.equal(w.people.length,96)
 assert.equal(new Set(w.people.map(p=>p.name)).size,96)
 assert.equal(healthy+latent+zombies+deaths,96)
 assert.equal(w.initial+w.turns-w.kills,zombies)
 assert.equal(w.bites-w.turns,latent)
 assert.equal(w.people.reduce((a,p)=>a+p.kills,0),w.kills)
 assert.deepEqual(balance(w),w.total)
 for(const bag of [...w.stock,...w.people.map(p=>p.bag)])assert.ok(bag.every(i=>Number.isInteger(i)&&i>=0))
}
function simulate(seed,z,steps,kind){
 const w=town(seed,z);verify(w)
 if(kind)intervene(w,kind)
 for(let t=0;t<steps;t++){
  const prev=w.people.map(p=>p.at)
  advance(w);verify(w)
  for(const p of w.people)if(prev[p.id]!==p.at)assert.ok(network[+w.cut].adj[prev[p.id]].includes(p.at))
 }
 return w
}
for(const z of [0,96]){const w=simulate(5,z,120);assert.equal(w.bites+w.turns+w.kills,0)}
assert.deepEqual(simulate(7,8,42,'bridge'), simulate(7,8,42,'bridge'))
for(const seed of [8,42]){
 for(const intervention of [null,'water','bridge','noise']){
  const w=simulate(seed,8,48,intervention)
  console.log(seed,intervention||'baseline',JSON.stringify(stats(w)))
  if(!intervention)assert.ok([w.loot,w.gifts,w.bites,w.kills,w.turns].every(n=>n>0))
 }
}
for(const z of [4,8,16]){
 let clear=0,wipe=0,total=0
 for(let seed=1;seed<=100;seed++){
  const w=simulate(seed,z,48)
  const {healthy,latent,zombies}=stats(w)
  clear+=Number(!latent&&!zombies&&healthy>0)
  wipe+=Number(!healthy&&!latent)
  total+=healthy+latent
 }
 console.log(JSON.stringify({initial:z,seeds:100,rounds:48,clear,wipe,contested:100-clear-wipe,meanLiving:total/100}))
}
console.log('PASS')
