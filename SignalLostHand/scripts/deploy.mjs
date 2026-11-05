import fs from 'node:fs';
import path from 'node:path';
const source=path.resolve('dist');
const target=path.resolve('../SignalLostUnity/Assets/StreamingAssets/hand');
const manifest=path.join(target,'.deploy-manifest.json');
function walk(directory,prefix=''){
  return fs.readdirSync(directory,{withFileTypes:true}).flatMap(e=>e.isDirectory()?walk(path.join(directory,e.name),prefix+e.name+'/'):[prefix+e.name]);
}
const files=walk(source);
fs.mkdirSync(target,{recursive:true});
const previous=fs.existsSync(manifest)?JSON.parse(fs.readFileSync(manifest,'utf8')):[];
for(const name of previous){
  const resolved=path.resolve(target,name);
  if(!resolved.startsWith(target+path.sep))throw new Error('Invalid previous deployment path');
  if(!files.includes(name)){
    if(fs.existsSync(resolved))fs.unlinkSync(resolved);
    if(fs.existsSync(resolved+'.meta'))fs.unlinkSync(resolved+'.meta');
  }
}
for(const name of files){
  const dest=path.join(target,name);fs.mkdirSync(path.dirname(dest),{recursive:true});fs.copyFileSync(path.join(source,name),dest);
}
fs.writeFileSync(manifest,JSON.stringify(files,null,2));
console.log('Hand console deployed to '+target);
