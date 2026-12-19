'use strict';
const $ = id => document.getElementById(id);
const token = location.hash.slice(1);
let ready = false, running = false, downloading = false, closed = false, objectUrl = null, voiceList = [];
function message(s, error=false) { $('message').textContent=s; $('message').classList.toggle('error',error); }
function status(s, kind='') { $('status').textContent=s; $('status').className='pill '+kind; }
async function api(path, options={}) {
  const headers = new Headers(options.headers||{});
  headers.set('Authorization','Bearer '+token);
  const response=await fetch(path,{...options,headers,cache:'no-store',redirect:'error'});
  if (!response.ok) {
    let detail; try { detail=(await response.json()).error?.message; } catch {}
    throw new Error(detail||('Lỗi HTTP '+response.status));
  }
  return response;
}
function controls(){
  const current=voiceList.find(v=>v.id===$('voice').value);
  $('generate').disabled=!ready||running||!$('text').value.trim()||!current;
  $('clone').disabled=!ready||running||!$('sample').files.length||!$('consent').checked||!$('voice-name').value.trim();
  $('delete').disabled=!ready||running||!current?.custom;
  $('voice').disabled=running||!voiceList.length;
  $('text').readOnly=running;$('clear').disabled=running;$('open-txt').disabled=running;
  $('temperature').disabled=running;
  $('sample').disabled=running;$('voice-name').disabled=running;$('consent').disabled=running;
  $('prepare').disabled=downloading||running;
  $('exit').disabled=running;
  $('save').disabled=!objectUrl;$('stop').disabled=!objectUrl;
}
async function poll(){
  if(closed)return;
  try{
    const r=await (await api('/studio/status')).json();
    ready=r.ready;downloading=r.downloading;
    $('setup').hidden=ready;
    $('setup-message').textContent=r.message;
    $('files').max=r.files_total||1;$('files').value=r.files_ready||0;
    $('file-count').textContent=r.files_ready+' / '+r.files_total+' thành phần đã có (không phải % dung lượng)';
    if (running) status('Đang tổng hợp');
    else if (downloading) status('Đang tải model','warn');
    else if (ready) status(r.model_loaded?'Đã nạp model':'AI sẵn sàng');
    else status('Chưa chuẩn bị','warn');
    controls();
  }catch(e){status('Mất kết nối','error');ready=false;controls();message(e.message,true);}
}
async function loadVoices(prefer){
  const r=await (await api('/v1/voices')).json();
  const prev=prefer||$('voice').value;
  voiceList=[...(r.presets||[]).map(v=>({...v,custom:false})),...(r.custom||[]).map(v=>({...v,custom:true}))];
  $('voice').replaceChildren();
  for(const v of voiceList){
    const option=document.createElement('option');
    option.value=v.id;option.textContent=v.name+(v.custom?' · Cá nhân':v.region?' · '+v.region:'');
    $('voice').append(option);
  }
  if(voiceList.some(v=>v.id===prev))$('voice').value=prev;
  else if(voiceList.some(v=>v.is_default))$('voice').value=voiceList.find(v=>v.is_default).id;
  describeVoice();controls();
}
function describeVoice(){
  const v=voiceList.find(v=>v.id===$('voice').value);
  $('voice-info').textContent=v?.custom?'Hồ sơ giọng được lưu trên PC.':v?.description||'';
}
function count(){ $('count').textContent=$('text').value.length.toLocaleString('vi-VN')+' / 6.000';controls(); }
$('text').addEventListener('input',count);
$('voice').addEventListener('change',()=>{describeVoice();controls();});
$('temperature').addEventListener('input',()=>{$('temp-label').value=$('temperature').value;});
$('open-txt').addEventListener('click',()=>$('txt-file').click());
$('txt-file').addEventListener('change',async()=>{
  const file=$('txt-file').files[0];if(!file)return;
  if(file.size>100000){message('Tệp quá lớn.',true);return;}
  const text=await file.text();if(text.length>6000){message('Tối đa 6.000 ký tự mỗi lượt.',true);return;}
  $('text').value=text;count();
});
$('clear').addEventListener('click',()=>{$('text').value='';count();});
for(const id of ['sample','consent','voice-name'])$(id).addEventListener('input',controls);
$('prepare').addEventListener('click',async()=>{
  if(!confirm('Tải model Base, codec và ONNX Runtime từ Hugging Face/GitHub chính thức? Cần vài GB đĩa trống.'))return;
  try{downloading=true;controls();await api('/studio/prepare',{method:'POST'});message('Đang tải. Không cần nhập API key.');await poll();}
  catch(e){downloading=false;controls();message(e.message,true);}
});
async function job(fn){
  if(running)return;running=true;controls();message('Đang xử lý…');status('Đang xử lý');
  try{await fn();}catch(e){message(e.message,true);}
  finally{running=false;controls();await poll();}
}
$('generate').addEventListener('click',()=>job(async()=>{
  const text=$('text').value.trim();
  if(!text || text.length>6000)throw new Error('Văn bản không hợp lệ.');
  const started=performance.now();
  const r=await api('/v1/audio/speech',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({input:text,voice:$('voice').value,temperature:Number($('temperature').value),response_format:'wav',stream:false})});
  const blob=await r.blob();
  if(blob.size<44 || !r.headers.get('content-type')?.includes('audio/'))throw new Error('Không nhận được WAV.');
  $('player').pause();if(objectUrl)URL.revokeObjectURL(objectUrl);
  objectUrl=URL.createObjectURL(blob);$('player').src=objectUrl;
  const seconds=r.headers.get('x-audio-seconds');
  $('audio-info').textContent='48 kHz · WAV PCM · '+(blob.size/1024).toFixed(1)+' KiB'+(seconds?' · '+seconds+' giây':'');
  message('Hoàn tất sau '+((performance.now()-started)/1000).toFixed(2)+' giây. Chọn Nghe hoặc Lưu WAV.');
}));
$('clone').addEventListener('click',()=>job(async()=>{
  const file=$('sample').files[0];if(!file||!$('consent').checked||!file.name.toLowerCase().endsWith('.wav'))throw new Error('Chọn WAV và xác nhận quyền sử dụng.');
  if(file.size>20*1024*1024)throw new Error('Tệp WAV tối đa 20 MiB.');
  const form=new FormData();form.append('name',$('voice-name').value.trim());form.append('id','voice-'+crypto.randomUUID().replaceAll('-',''));form.append('audio',file,file.name);
  const r=await (await api('/v1/voices/clone',{method:'POST',body:form})).json();
  await loadVoices(r.id);message('Đã lưu giọng cá nhân. Chọn Tạo giọng đọc để nghe thử.');
}));
$('delete').addEventListener('click',()=>job(async()=>{
  const v=voiceList.find(v=>v.id===$('voice').value);
  if(!v?.custom||!confirm('Xóa hồ sơ giọng '+v.name+'?'))return;
  await api('/v1/voices/'+encodeURIComponent(v.id),{method:'DELETE'});
  await loadVoices();message('Đã xóa giọng cá nhân.');
}));
$('stop').addEventListener('click',()=>{$('player').pause();$('player').currentTime=0;});
$('save').addEventListener('click',()=>{
  if(!objectUrl)return;const a=document.createElement('a');a.href=objectUrl;a.download='tts-rust-'+new Date().toISOString().slice(0,10)+'.wav';a.click();
});
$('exit').addEventListener('click',async()=>{
  if(!confirm('Thoát lõi Rust? Nếu đang tải, lần sau có thể tiếp tục các tệp chưa hoàn tất.'))return;
  try{await api('/studio/quit',{method:'POST'});closed=true;ready=false;controls();status('Đã đóng');message('Đã thoát Studio. Đóng tab này và mở lại từ icon khi cần.');$('exit').disabled=true;}catch(e){message(e.message,true);}
});
async function init(){
  count();
  if(!/^[0-9a-f]{32}$/.test(token)){message('Phiên làm việc không hợp lệ. Mở Studio qua icon.',true);status('Chưa kết nối','error');return;}
  await poll();try{await loadVoices();}catch(e){message(e.message,true);}
  setInterval(poll,2500);
}
init();