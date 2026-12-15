// The page's link to the Voxa app (WebView2 postMessage, JSON objects).
// page -> app: {type:'ready'}, {type:'patch',op,arg,seq}, {type:'openFolder'}, {type:'refreshMics'},
//              {type:'testPaste'}, {type:'toggle'}, {type:'keyCapture',on}, {type:'flushed'}
// app -> page: {type:'state',data:{cfg,hist,dict,snips,use},phase,mics,keyReady,log,dir,seq}, {type:'toast',text}, {type:'view',v}
(function(){
  'use strict';
  const wv=window.chrome&&window.chrome.webview;
  const handlers={};
  let seq=0; // patch sequence number; the app echoes the last one it applied as state.seq
  window.voxa={
    available:!!wv,
    send(type,extra){if(wv)wv.postMessage(Object.assign({},extra||{},{type}))},
    patch(op,arg){seq++;this.send('patch',{op,arg,seq});return seq},
    on(type,fn){(handlers[type]=handlers[type]||[]).push(fn)}
  };
  if(wv)wv.addEventListener('message',e=>{
    const m=e.data;if(!m||typeof m.type!=='string')return;
    for(const fn of handlers[m.type]||[]){try{fn(m)}catch(err){console.error(err)}}
  });
})();
