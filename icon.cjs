const fs=require('fs'),{Resvg}=require('@resvg/resvg-js');
const logo=fs.readFileSync('logo.svg');
const sizes=[16,24,32,48,64,128,256];
let header=Buffer.alloc(6+16*sizes.length);header[2]=1;header[4]=sizes.length;let data=[header],pos=header.length;
sizes.forEach((s,i)=>{
 const png=new Resvg(logo,{fitTo:{mode:'width',value:s}}).render().asPng(),at=6+16*i;
 header[at]=header[at+1]=s%256;header.writeUInt16LE(1,at+4);header.writeUInt16LE(32,at+6);header.writeUInt32LE(png.length,at+8);header.writeUInt32LE(pos,at+12);
 data.push(png);pos+=png.length
});
fs.writeFileSync('FeiTou.ico',Buffer.concat(data));

