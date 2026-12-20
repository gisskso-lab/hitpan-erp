// 판정기준표 기계 대조 — 근거 원문 인용이 그 경로 그 줄에 글자 그대로 있는가 (PL-214 · 평가서 §3-1 ⓐ)
// 쓰는 법: node scripts/criteria/quote-check.js <레포 루트> <기준표.md ...>
const fs=require('fs'),path=require('path');
const [root,...files]=process.argv.slice(2);
const cache={};
function line(p,n){ if(!(p in cache)){ try{cache[p]=fs.readFileSync(path.join(root,p),'utf8').split(/\r?\n/);}catch(e){cache[p]=null;} } const L=cache[p]; return L&&L[n-1]!==undefined?L[n-1]:null; }
let tot={rows:0,ok:0,bad:0,none:0};
for(const f of files){
  const out=[]; let c={rows:0,ok:0,bad:0,none:0};
  for(const raw of fs.readFileSync(f,'utf8').split(/\r?\n/)){
    if(!/^\|\s*(T-\d+|C-\d+|E-\d+|P-\d+)/.test(raw)) continue;
    const cols=raw.split(/(?<!\\)\|/).map(s=>s.trim()); // ['',id,축,기대값,경로,인용,등급,...]
    const id=cols[1], refs=(cols[4]||'').replace(/`/g,''), quotes=[...(cols[5]||'').matchAll(/「(.+?)」/g)].map(m=>m[1].replace(/\\\|/g,'|'));
    const pairs=[...refs.matchAll(/([^\s;:]+\.(?:md|cs|razor|sql|js|json)):(\d+)/g)].map(m=>[m[1],+m[2]]);
    c.rows++;
    if(!pairs.length||!quotes.length){c.none++; out.push(`${id}\t없음`); continue;}
    let ok=true, why=[];
    // 인용 하나하나가 그 줄에 적은 경로:줄 가운데 하나에 글자 그대로 있어야 한다(근거 줄 밖 글은 불일치)
    quotes.forEach(q=>{ const hit=pairs.some(pr=>{const L=line(pr[0],pr[1]); return L!==null&&(L.includes(q)||L.replace(/\\\|/g,'|').includes(q));}); if(!hit){ok=false; why.push('「'+q.slice(0,30)+'」');} });
    if(ok){c.ok++; out.push(`${id}\t일치`);} else {c.bad++; out.push(`${id}\t불일치\t${why.join(' ; ')}`);}
  }
  console.log(`## ${path.basename(f)}  줄 ${c.rows} · 일치 ${c.ok} · 불일치 ${c.bad} · 근거없음 ${c.none}`); out.forEach(x=>console.log(x));
  for(const k in tot) tot[k]+=c[k];
}
console.log(`## 합  줄 ${tot.rows} · 일치 ${tot.ok} · 불일치 ${tot.bad} · 근거없음 ${tot.none}`);
