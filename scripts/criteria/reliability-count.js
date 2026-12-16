// 판정기준 신뢰도 기계 셈 (평가서 §3 · PL-214) — 줄이 분자에 드는 조건:
// ⓐ 기계 대조 일치(quote-check 와 같은 법) ⓑ 그 줄을 쓴 회차(작성자 칸 「n회」 · 없으면 1회)의 사람 대조가 「일치」
// ⓒ 등급 C · A · B (보류 · 보류(부분) 아님). 반올림 없이 내림.
// 쓰는 법: node scripts/criteria/reliability-count.js <레포 루트> <판정기준 폴더>
const fs=require('fs'),path=require('path');
const [root,dir]=process.argv.slice(2);
const cache={};
function line(p,n){ if(!(p in cache)){ try{cache[p]=fs.readFileSync(path.join(root,p),'utf8').split(/\r?\n/);}catch(e){cache[p]=null;} } const L=cache[p]; return L&&L[n-1]!==undefined?L[n-1]:null; }
const RX=/^\|\s*(T-\d+|C-\d+|E-\d+|P-\d+)/;
const units=fs.readdirSync(dir).filter(f=>/^20261216_판정기준표_U.+\.md$/.test(f)).map(f=>f.match(/_(U[0-9U]+)\.md$/)[1]);
let T={rows:0,num:0}; const why={};
for(const u of units){
  const conf={}; let round=1;
  const cf=path.join(dir,`20261216_판정기준확인표_${u}.md`);
  for(const raw of fs.readFileSync(cf,'utf8').split(/\r?\n/)){
    const h=raw.match(/^## (\d+)회/); if(h){round=+h[1]; continue;}
    if(!RX.test(raw)) continue; const c=raw.split(/(?<!\\)\|/).map(s=>s.trim());
    (conf[c[1]]=conf[c[1]]||{})[round]=c[3];
  }
  let n={rows:0,num:0};
  for(const raw of fs.readFileSync(path.join(dir,`20261216_판정기준표_${u}.md`),'utf8').split(/\r?\n/)){
    if(!RX.test(raw)) continue; const c=raw.split(/(?<!\\)\|/).map(s=>s.trim()); n.rows++;
    const id=c[1], grade=c[6], wr=(c[7].match(/(\d+)회/)||[,1])[1]*1;
    const refs=(c[4]||'').replace(/`/g,''), quotes=[...(c[5]||'').matchAll(/「(.+?)」/g)].map(m=>m[1].replace(/\\\|/g,'|'));
    const pairs=[...refs.matchAll(/([^\s;:]+\.(?:md|cs|razor|sql|js|json)):(\d+)/g)].map(m=>[m[1],+m[2]]);
    const mach=pairs.length&&quotes.length&&quotes.every(q=>pairs.some(pr=>{const L=line(pr[0],pr[1]);return L!==null&&(L.includes(q)||L.replace(/\\\|/g,'|').includes(q));}));
    const g=/^(A|B|C)$/.test(grade); const hum=(conf[id]||{})[wr];
    let k; if(!g) k='등급 보류'; else if(!mach) k='기계 어긋남'; else if(hum===undefined) k=`사람 대조 ${wr}회 없음`; else if(!/^일치/.test(hum)) k=`사람 ${hum}`; else {k='분자'; n.num++;}
    why[k]=(why[k]||0)+1;
  }
  console.log(`${u}\t줄 ${n.rows}\t분자 ${n.num}`); T.rows+=n.rows; T.num+=n.num;
}
const pct=Math.floor(T.num/T.rows*10000)/100;
console.log(`합\t줄 ${T.rows}\t분자 ${T.num}\t신뢰도 ${pct}%`);
console.log(Object.entries(why).map(([k,v])=>`${k} ${v}`).join(' · '));
