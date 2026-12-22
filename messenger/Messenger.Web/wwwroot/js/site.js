(() => {
  const root = document.getElementById("messengerApp");
  if (!root) return;
  const apiBase = (root.dataset.apiBase || "https://localhost:7046").replace(/\/$/, "");
  const $ = id => document.getElementById(id);
  const state = {
    token: sessionStorage.getItem("messengerToken"), userId: sessionStorage.getItem("messengerUserId"),
    userName: sessionStorage.getItem("messengerUserName"), email: sessionStorage.getItem("messengerEmail"),
    register: false, selectedUser: null, connection: null, logMode: "entries",
    urls: JSON.parse(localStorage.getItem("messengerUrls") || "[]")
  };
  const headers = json => ({ ...(json ? { "Content-Type": "application/json" } : {}), ...(state.token ? { Authorization: "Bearer " + state.token } : {}) });
  function toast(message) { const el=$("toast"); el.textContent=message; el.classList.add("show"); setTimeout(()=>el.classList.remove("show"),2800); }
  async function api(path, options={}) {
    const response=await fetch(apiBase+path,{...options,headers:{...headers(options.body && !(options.body instanceof FormData)),...(options.headers||{})}});
    if(response.status===204)return null;
    const body=await response.json().catch(()=>({}));
    if(!response.ok)throw new Error(body.message||body.error||response.statusText||"Ошибка запроса");
    return body;
  }
  function saveToken(result) {
    state.token=result.token; state.userId=result.userId; state.userName=result.userName; state.email=$("email").value;
    sessionStorage.setItem("messengerToken",state.token); sessionStorage.setItem("messengerUserId",state.userId);
    sessionStorage.setItem("messengerUserName",state.userName||"Пользователь"); sessionStorage.setItem("messengerEmail",state.email);
    showWorkspace();
  }
  function showWorkspace() {
    $("authPanel").classList.add("hidden"); $("workspace").classList.remove("hidden");
    $("accountName").textContent=state.userName||"Пользователь"; $("accountEmail").textContent=state.email||"";
    $("avatar").textContent=(state.userName||"U").slice(0,1).toUpperCase();
    loadUsers(); loadFiles(); renderUrls();
  }
  function showAuth(message="") { $("workspace").classList.add("hidden"); $("authPanel").classList.remove("hidden"); $("authMessage").textContent=message; }
  function clearAuth() {
    ["messengerToken","messengerUserId","messengerUserName","messengerEmail"].forEach(k=>sessionStorage.removeItem(k));
    if(state.connection){state.connection.stop();state.connection=null;} state.token=state.userId=state.userName=state.email=null; showAuth();
  }
  function toggleAuth(register) {
    state.register=register; $("showLogin").classList.toggle("active",!register); $("showRegister").classList.toggle("active",register);
    $("nameField").classList.toggle("hidden",!register); $("authSubmit").textContent=register?"Создать аккаунт":"Войти";
    $("password").autocomplete=register?"new-password":"current-password";
  }
  $("showLogin").onclick=()=>toggleAuth(false); $("showRegister").onclick=()=>toggleAuth(true);
  $("authForm").addEventListener("submit",async e=>{
    e.preventDefault(); $("authMessage").textContent="";
    try {
      const payload={email:$("email").value.trim(),password:$("password").value};
      if(state.register)payload.name=$("name").value.trim();
      saveToken(await api("/api/auth/"+(state.register?"register":"login"),{method:"POST",body:JSON.stringify(payload)}));
    } catch(error) {$("authMessage").textContent=error.message;}
  });
  $("googleLogin").href=apiBase+"/Account/ExternalLogin?provider=Google";
  $("logoutButton").onclick=clearAuth;
  async function exchangeGoogleCode() {
    const params=new URLSearchParams(location.search), code=params.get("oauth_code"), error=params.get("oauth_error");
    if(error){history.replaceState({},"",location.pathname);showAuth("Ошибка Google OAuth: "+error);return;}
    if(!code)return;
    history.replaceState({},"",location.pathname);
    try {const result=await api("/api/auth/external/exchange",{method:"POST",body:JSON.stringify({code})});saveToken(result);}
    catch(e){showAuth(e.message);}
  }

  document.querySelectorAll(".nav-link").forEach(button=>button.addEventListener("click",()=>{
    document.querySelectorAll(".nav-link").forEach(b=>b.classList.toggle("active",b===button));
    document.querySelectorAll(".content-panel").forEach(p=>p.classList.toggle("hidden",p.id!==button.dataset.panel));
    $("pageTitle").textContent=button.textContent;
    if(button.dataset.panel==="logsPanel")loadLogs(); if(button.dataset.panel==="filesPanel")loadFiles();
  }));

  async function loadUsers() {
    try {
      const users=await api("/api/users"); $("usersList").replaceChildren();
      users.forEach(user=>{
        const button=document.createElement("button");button.className="user-item"+(state.selectedUser?.id===user.id?" active":"");
        const avatar=document.createElement("span");avatar.className="avatar";avatar.textContent=(user.name||"?").slice(0,1).toUpperCase();
        const label=document.createElement("span");label.innerHTML="<strong></strong><small></small>";
        label.querySelector("strong").textContent=user.name;label.querySelector("small").textContent=user.email;
        button.append(avatar,label);button.onclick=()=>selectUser(user);$("usersList").append(button);
      });
      if(!users.length)$("usersList").textContent="Других пользователей пока нет.";
    } catch(e){toast(e.message);}
  }
  $("refreshUsers").onclick=loadUsers;
  async function selectUser(user) {
    state.selectedUser=user;$("chatTitle").textContent=user.name;$("chatSubtitle").textContent=user.email;
    $("chatAvatar").textContent=(user.name||"?").slice(0,1).toUpperCase();
    $("messageInput").disabled=false;$("sendMessageButton").disabled=false;await loadMessages();await connectChat();loadUsers();
  }
  async function loadMessages() {
    if(!state.selectedUser)return;
    try {const messages=await api("/api/messages/"+encodeURIComponent(state.selectedUser.id));$("messagesList").replaceChildren();messages.forEach(addMessage);$("messagesList").scrollTop=$("messagesList").scrollHeight;}
    catch(e){toast(e.message);}
  }
  function addMessage(message) {
    const node=document.createElement("div");node.className="message-bubble"+(message.senderId===state.userId?" mine":"");
    const content=document.createElement("div");content.textContent=message.content;
    const time=document.createElement("small");time.textContent=new Date(message.timestamp).toLocaleString();
    node.append(content,time);$("messagesList").append(node);
  }
  async function connectChat() {
    if(state.connection||!window.signalR)return;
    state.connection=new signalR.HubConnectionBuilder().withUrl(apiBase+"/chatHub",{accessTokenFactory:()=>state.token}).withAutomaticReconnect().build();
    state.connection.on("ReceiveMessage",m=>{if(state.selectedUser&&(m.senderId===state.selectedUser.id||m.receiverId===state.selectedUser.id))addMessage(m);});
    state.connection.onreconnecting(()=>$("connectionStatus").textContent="Переподключение…");
    state.connection.onreconnected(()=>$("connectionStatus").textContent="Подключено");
    state.connection.onclose(()=>$("connectionStatus").textContent="Отключено");
    try{await state.connection.start();$("connectionStatus").textContent="Подключено";}
    catch(e){$("connectionStatus").textContent="Нет соединения";toast("SignalR: "+e.message);}
  }
  $("messageForm").addEventListener("submit",async e=>{
    e.preventDefault();const content=$("messageInput").value.trim();
    if(!content||!state.selectedUser||!state.connection)return;
    try{await state.connection.invoke("SendMessage",state.selectedUser.id,content);$("messageInput").value="";addMessage({senderId:state.userId,content,timestamp:new Date().toISOString()});}
    catch(error){toast("Не удалось отправить: "+error.message);}
  });

  async function loadFiles() {
    try {
      const files=await api("/api/files");$("filesList").replaceChildren();
      files.forEach(file=>{
        const row=document.createElement("div");row.className="data-row";
        const info=document.createElement("div");info.innerHTML="<strong></strong><small></small>";
        info.querySelector("strong").textContent=file.fileName;info.querySelector("small").textContent=bytes(file.size)+" · "+new Date(file.uploadDate).toLocaleString();
        const actions=document.createElement("div");actions.className="row-actions";
        const preview=document.createElement("button");preview.textContent="Просмотр";preview.onclick=()=>previewFile(file.id);
        const download=document.createElement("button");download.textContent="Скачать";download.onclick=()=>downloadFile(file);
        const remove=document.createElement("button");remove.textContent="Удалить";remove.onclick=()=>deleteFile(file.id);
        actions.append(preview,download,remove);row.append(info,actions);$("filesList").append(row);
      });
      if(!files.length)$("filesList").textContent="Файлов пока нет.";
    } catch(e){toast(e.message);}
  }
  $("refreshFiles").onclick=loadFiles;
  $("uploadForm").addEventListener("submit",e=>{
    e.preventDefault();const file=$("fileInput").files[0];if(!file)return;
    const form=new FormData();form.append("file",file);const xhr=new XMLHttpRequest();
    xhr.open("POST",apiBase+"/api/files/upload");xhr.setRequestHeader("Authorization","Bearer "+state.token);
    xhr.upload.onprogress=e=>{if(e.lengthComputable)$("uploadProgress").value=Math.round(e.loaded/e.total*100);};
    xhr.onload=()=>{let body={};try{body=JSON.parse(xhr.responseText);}catch{}$("uploadStatus").textContent=xhr.status>=200&&xhr.status<300?"Загрузка завершена":(body.message||"Ошибка загрузки");if(xhr.status>=200&&xhr.status<300){$("fileInput").value="";loadFiles();}};
    xhr.onerror=()=>$("uploadStatus").textContent="Сетевая ошибка";$("uploadProgress").value=0;$("uploadStatus").textContent="Загрузка…";xhr.send(form);
  });
  async function previewFile(id){try{const f=await api("/api/files/"+id+"/content");$("filePreview").textContent=f.fileName+"\n\n"+f.content;$("filePreview").classList.remove("hidden");}catch(e){toast(e.message);}}
  async function downloadFile(file){try{const r=await fetch(apiBase+"/api/files/"+file.id+"/download",{headers:headers(false)});if(!r.ok)throw new Error("Не удалось скачать файл");const blob=await r.blob(),url=URL.createObjectURL(blob),a=document.createElement("a");a.href=url;a.download=file.fileName;a.click();URL.revokeObjectURL(url);}catch(e){toast(e.message);}}
  async function deleteFile(id){if(!confirm("Удалить файл?"))return;try{await api("/api/files/"+id,{method:"DELETE"});loadFiles();}catch(e){toast(e.message);}}

  document.querySelectorAll("[data-log-mode]").forEach(b=>b.onclick=()=>{state.logMode=b.dataset.logMode;document.querySelectorAll("[data-log-mode]").forEach(x=>x.classList.toggle("active",x===b));loadLogs();});
  $("logFilters").onsubmit=e=>{e.preventDefault();loadLogs();};
  $("parseLogs").onclick=async()=>{try{const r=await api("/api/logparser/parse",{method:"POST"});toast("Импортировано строк: "+r.entriesParsed);loadLogs();}catch(e){toast(e.message);}};
  async function loadLogs() {
    const q=new URLSearchParams();if($("logFrom").value)q.set("from",new Date($("logFrom").value).toISOString());
    if($("logTo").value)q.set("to",new Date($("logTo").value).toISOString());if($("logIp").value.trim())q.set("ip",$("logIp").value.trim());
    const route=state.logMode==="ip"?"/api/logparser/group-by-ip":state.logMode==="date"?"/api/logparser/group-by-date":"/api/logparser";
    try {
      const rows=await api(route+(q.size?"?"+q:""));$("logsList").replaceChildren();
      rows.forEach(item=>{
        const row=document.createElement("div");row.className="data-row";const info=document.createElement("div");info.innerHTML="<strong></strong><small></small>";
        if(state.logMode==="entries"){info.querySelector("strong").textContent=item.ipAddress+" · "+item.method+" "+item.url;info.querySelector("small").textContent=new Date(item.timestamp).toLocaleString()+" · HTTP "+item.statusCode+" · "+bytes(item.size);}
        else if(state.logMode==="ip"){info.querySelector("strong").textContent=item.ipAddress;info.querySelector("small").textContent=item.requestCount+" запросов · "+bytes(item.totalBytes)+" · средний HTTP "+Number(item.avgStatusCode).toFixed(1);}
        else{info.querySelector("strong").textContent=new Date(item.date).toLocaleDateString();info.querySelector("small").textContent=item.requestCount+" запросов · "+bytes(item.totalBytes);}
        row.append(info);$("logsList").append(row);
      });
      if(!rows.length)$("logsList").textContent="Записей не найдено.";
    }catch(e){$("logsList").textContent=e.message;}
  }

  $("urlForm").onsubmit=e=>{
    e.preventDefault();try{const parsed=new URL($("urlInput").value.trim());if(!["http:","https:"].includes(parsed.protocol))throw new Error();
      state.urls.push({url:parsed.href,label:$("urlLabel").value.trim()||parsed.hostname});localStorage.setItem("messengerUrls",JSON.stringify(state.urls));
      $("urlInput").value="";$("urlLabel").value="";renderUrls();
    }catch{toast("Введите корректный HTTP или HTTPS URL.");}
  };
  function renderUrls(){
    $("urlsList").replaceChildren();state.urls.forEach((item,index)=>{
      const row=document.createElement("div");row.className="data-row";const info=document.createElement("div");info.innerHTML="<strong></strong><small></small>";
      info.querySelector("strong").textContent=item.label;info.querySelector("small").textContent=item.url;
      const actions=document.createElement("div");actions.className="row-actions";const open=document.createElement("a");open.textContent="Открыть";open.href=item.url;open.target="_blank";open.rel="noopener noreferrer";
      const remove=document.createElement("button");remove.textContent="Удалить";remove.onclick=()=>{state.urls.splice(index,1);localStorage.setItem("messengerUrls",JSON.stringify(state.urls));renderUrls();};
      actions.append(open,remove);row.append(info,actions);$("urlsList").append(row);
    });if(!state.urls.length)$("urlsList").textContent="Добавьте первый URL.";
  }
  function bytes(n){if(!n)return"0 Б";const u=["Б","КБ","МБ","ГБ"],i=Math.min(Math.floor(Math.log(n)/Math.log(1024)),3);return(n/Math.pow(1024,i)).toFixed(i?1:0)+" "+u[i];}
  if(state.token)showWorkspace();else showAuth();exchangeGoogleCode();
})();
