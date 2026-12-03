using System.Net;
using System.Text;
using System.Text.Json;
using SE2Hosas.Config;
using SE2Hosas.Flight;
using SE2Hosas.Input;

namespace SE2Hosas;

/// <summary>
/// Tiny local web page for live tuning while flying: http://localhost:8742/ (next free port if taken).
/// Shows every controller and its live axes/buttons, the merged commands, CA state and ship
/// telemetry, and lets you edit every Tuning value. Localhost only.
/// </summary>
public static class TuningServer
{
    public static string? Url { get; private set; }
    private static HttpListener? _listener;

    public static void Start()
    {
        if (_listener != null) return;
        for (int port = 8742; port < 8762; port++)
        {
            var l = new HttpListener();
            l.Prefixes.Add($"http://localhost:{port}/");
            try
            {
                l.Start();
                _listener = l;
                Url = $"http://localhost:{port}/";
                break;
            }
            catch { l.Close(); }
        }
        if (_listener == null) return;
        var t = new Thread(Serve) { IsBackground = true, Name = "SE2Hosas tuning page" };
        t.Start();
    }

    public static void Stop() { try { _listener?.Stop(); } catch { } }

    private static void Serve()
    {
        while (_listener is { IsListening: true })
        {
            HttpListenerContext ctx;
            try { ctx = _listener.GetContext(); } catch { return; }
            try { Handle(ctx); }
            catch { try { ctx.Response.StatusCode = 500; ctx.Response.Close(); } catch { } }
        }
    }

    private static void Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        string path = req.Url?.AbsolutePath ?? "/";
        // Only answer requests addressed to localhost (blocks other web pages / DNS rebinding from poking the game).
        string host = req.UserHostName ?? "";
        string? origin = req.Headers["Origin"];
        if (!host.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase) ||
            (origin != null && !origin.Equals("http://" + host, StringComparison.OrdinalIgnoreCase)))
        {
            ctx.Response.StatusCode = 403;
            ctx.Response.Close();
            return;
        }
        string body;
        string type = "application/json";
        switch (path)
        {
            case "/state": body = StateJson(); break;
            case "/set" when req.HttpMethod == "POST":
                Controls.SetTuning(Controls.Tuning.With(req.QueryString["k"] ?? "", req.QueryString["v"] ?? ""), save: false);
                body = "{}"; break;
            case "/defaults" when req.HttpMethod == "POST": Controls.SetTuning(new Tuning(), save: false); body = "{}"; break;
            case "/toggleCA" when req.HttpMethod == "POST": Controls.ToggleComputerAssist(); body = "{}"; break;
            case "/toggleRot" when req.HttpMethod == "POST": Controls.ToggleRotationAssist(); body = "{}"; break;
            case "/history":
            {
                string? file = ConfigStore.ResolveHistoryFile(Controls.Bindings, req.QueryString["file"] ?? "");
                body = JsonSerializer.Serialize(file == null ? new List<object>() : VersionedFile.List(file).Select(e => (object)new { e.Name, time = e.Time.ToString("yyyy-MM-dd HH:mm:ss"), e.Reason }).ToList());
                break;
            }
            // Changes state: POST only, so a plain link or <img> on another page can't trigger it. These write files, also POST only (a browser always sends Origin on a cross-site POST, which the check above rejects).
            case "/save" when req.HttpMethod == "POST": Controls.SetTuning(Controls.Tuning, save: true); body = "{}"; break;
            case "/deviceset" when req.HttpMethod == "POST": Controls.SetActiveDeviceSet(req.QueryString["id"] ?? ""); body = "{}"; break;
            case "/rename" when req.HttpMethod == "POST": Controls.SetDeviceName(req.QueryString["usb"] ?? "", req.QueryString["name"] ?? ""); body = "{}"; break;
            case "/restore" when req.HttpMethod == "POST":
                body = JsonSerializer.Serialize(new { error = Controls.RestoreVersion(req.QueryString["file"] ?? "", req.QueryString["entry"] ?? "") });
                break;
            default: body = Page; type = "text/html; charset=utf-8"; break;
        }
        var bytes = Encoding.UTF8.GetBytes(body);
        ctx.Response.ContentType = type;
        ctx.Response.Headers["Cache-Control"] = "no-store";
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes);
        ctx.Response.Close();
    }

    private static string StateJson()
    {
        var snap = InputDevices.Current;
        var st = Controls.State;
        var c = st.Commands;
        var t = Controls.Tuning;
        var b = Controls.Bindings;
        var obj = new
        {
            deviceSets = b.Available.Select(i => new { i.Id, i.Name, i.Error }),
            activeId = b.ActiveId,
            activeName = b.Active?.Name ?? "",
            problems = Controls.Problems,
            historyFiles = ConfigStore.HistoryFiles(b).Select(h => new { file = h.File, unreadable = h.Unreadable }),
            configStamp = ConfigStore.Signature(),
            flying = Controls.Active,
            ca = Controls.Dampeners,
            caLabel = Controls.TranslationLabel,
            rot = Controls.RotationAssist,
            gyroMode = Controls.GyroMode,
            throttle = st.Throttle,
            focused = snap.GameFocused,
            ship = Controls.Ship,
            commands = new { c.Forward, c.Right, c.Up, c.Pitch, c.Yaw, c.Roll },
            devices = snap.Devices.Select(d => new
            {
                d.Name, d.Kind, d.SameNameIndex, d.Id, d.UsbId, friendly = b.FriendlyName(d.UsbId),
                axes = d.AxisNames.Zip(d.Axes, (n, v) => new { n, v }),
                pressed = d.ButtonNames.Where((_, i) => d.Buttons[i]),
            }),
            tuning = Tuning.Fields().Select(p => new { name = p.Name, value = p.GetValue(t), kind = p.PropertyType == typeof(bool) ? "bool" : "num", help = Tuning.Help(p), perSet = Tuning.IsPerDeviceSet(p) }),
            folder = ConfigStore.Root,
        };
        return JsonSerializer.Serialize(obj);
    }

    private const string Page = """
<!DOCTYPE html><html><head><meta charset="utf-8"><title>SE2 HOSAS tuning</title>
<style>
body{font:14px system-ui,sans-serif;background:#111418;color:#dde;margin:0;padding:16px;display:grid;grid-template-columns:minmax(320px,1fr) minmax(320px,1fr);gap:16px}
h1{grid-column:1/-1;margin:0;font-size:20px} h2{font-size:15px;margin:0 0 8px;color:#9bd}
section{background:#1b2027;border-radius:8px;padding:12px}
.row{display:flex;align-items:center;gap:8px;margin:3px 0}.row label{width:190px;color:#bbc}
.bar{flex:1;height:10px;background:#2a313b;border-radius:5px;position:relative;overflow:hidden}
.bar i{position:absolute;top:0;bottom:0;background:#5ab0ff}.bar b{position:absolute;left:50%;top:0;bottom:0;width:1px;background:#556}
.num{width:44px;text-align:right;font-variant-numeric:tabular-nums;color:#889}
input[type=number]{width:90px;background:#0e1115;color:#dde;border:1px solid #334;border-radius:4px;padding:2px 4px}
button{background:#2d6cdf;color:#fff;border:0;border-radius:5px;padding:6px 12px;margin:4px 4px 0 0;cursor:pointer}
button.alt{background:#39414d}.assist{font-size:22px;font-weight:700}.on{color:#5f5}.off{color:#fa5}
.help{margin:-2px 0 6px 198px;font-size:11px}.note{background:#3a3220;color:#fd9;border-radius:6px;padding:8px;margin:8px 0;font-size:13px;display:none}.assist{font-size:16px}.dev{margin-bottom:10px}.dev small{color:#778}.pressed{color:#fd6;min-height:1em}.muted{color:#778;font-size:12px}button.small{padding:1px 8px;font-size:11px;margin:0 0 0 6px}select{background:#0e1115;color:#dde;border:1px solid #334;border-radius:4px;padding:3px 6px}
.grp{border-left:4px solid;border-radius:6px;padding:6px 10px;margin:10px 0}.grp h3{margin:0 0 6px;font-size:14px}
.global{border-color:#7a8;background:#18211c}.global h3{color:#9dc0a6}.perset{border-color:#c9a14a;background:#221e15}.perset h3{color:#e6c172}
.bad{background:#3a1d1d;color:#f9a;border-radius:6px;padding:0 8px;font-size:13px;white-space:pre-line}.bad:not(:empty){padding:8px;margin:6px 0}
.warn{background:#3a3220;color:#fd9;border-radius:6px;padding:8px;font-size:12px}
</style></head><body>
<h1>SE2 HOSAS: live tuning</h1>
<section><h2>Flight</h2>
<div class="row"><label for="prof">Device set</label><select id="prof" onchange="fetch('/deviceset?id='+encodeURIComponent(this.value),{method:'POST'})"></select><span id="flying" class="muted"></span></div>
<div id="problems" class="bad"></div>
<div class="row"><span class="assist" id="ca"></span><button onclick="fetch('/toggleCA',{method:'POST'})" title="Presses the game's dampener toggle (Z). Rotation assist follows it.">Toggle CA (Z)</button></div>
<div class="row"><span class="assist" id="rot"></span><button class="alt" onclick="fetch('/toggleRot',{method:'POST'})" title="Rotational dampening on its own (Shift+Z).">Toggle rotation (Shift+Z)</button></div>
<div id="gyro" class="note"></div>
<div id="ship" class="muted"></div><div id="focus" class="muted"></div>
<h2 style="margin-top:12px">This ship as built</h2><div id="caps" class="muted"></div>
<h2 style="margin-top:12px">Merged commands</h2><div id="cmds"></div>
<h2 style="margin-top:12px">Controllers</h2><div id="devs"></div></section>
<section><h2>Tuning <span class="muted">(changes apply instantly; Save writes them)</span></h2>
<button onclick="fetch('/save',{method:'POST'}).then(()=>flash('Saved (the old versions are kept)'))">Save tuning</button>
<button class="alt" onclick="if(confirm('Reset all tuning to defaults? (not saved until you press Save)'))fetch('/defaults',{method:'POST'}).then(()=>{built=false})">Defaults</button>
<span id="msg" class="muted"></span>
<p class="muted">Global settings apply to every device set and are saved in settings.json. The device-set settings belong to the active device set only and are saved in its own file, so each controller setup keeps its own feel. Switching device sets drops unsaved changes.</p>
<div class="grp global"><h3>Global <span class="muted">settings.json</span></h3><div id="tuneG"></div></div>
<div class="grp perset"><h3 id="setTitle"></h3><div id="tuneD"></div></div>
<h2 style="margin-top:16px">History and restore</h2>
<p class="warn">Every change the plugin makes to a bindings or settings file, and every hand edit it notices, is kept as a version you can restore. Nothing is ever deleted: the history folder grows until you clean it up yourself (a "keep last N" setting is planned). Restoring is itself a new version, so it can be undone.</p>
<div class="row"><label for="hfile">Files which can be restored</label><select id="hfile" onchange="loadHistory()"></select></div>
<div class="row"><label for="hver">Version of File Selected Above to Restore</label><select id="hver" style="max-width:380px"></select><button class="alt" onclick="restore()">Restore</button></div>
<p class="muted" id="files"></p></section>
<script>
let built=false;
const el=(t,c,txt)=>{const e=document.createElement(t);if(c)e.className=c;if(txt!=null)e.textContent=txt;return e};
function bar(label,v,unit){const r=el('div','row');r.append(el('label',null,label));const b=el('div','bar');const i=el('i');
 const x=Math.max(-1,Math.min(1,v));if(unit){i.style.left='0';i.style.width=(x*100)+'%'}else{i.style.left=(x<0?50+x*50:50)+'%';i.style.width=Math.abs(x*50)+'%'}
 b.append(el('b'),i);r.append(b,el('span','num',v.toFixed(2)));return r}
function flash(m){const s=document.getElementById('msg');s.textContent=m;setTimeout(()=>s.textContent='',1500)}
let builtFor='';
function buildTune(t){const g=document.getElementById('tuneG'),dv=document.getElementById('tuneD');g.innerHTML='';dv.innerHTML='';for(const f of t){const d=f.perSet?dv:g;const r=el('div','row');r.append(el('label',null,f.name));
 r.title=f.help||'';const i=el('input');if(f.kind==='bool'){i.type='checkbox';i.checked=f.value;i.onchange=()=>fetch(`/set?k=${f.name}&v=${i.checked}`,{method:'POST'})}
 else{i.type='number';i.step='any';i.value=f.value;i.onchange=()=>fetch(`/set?k=${f.name}&v=${i.value}`,{method:'POST'})}i.id='t_'+f.name;r.append(i);d.append(r);if(f.help)d.append(el('div','muted help',f.help))}built=true}
async function loadHistory(){const f=document.getElementById('hfile').value;const v=document.getElementById('hver');v.innerHTML='';if(!f)return;
 const list=await (await fetch('/history?file='+encodeURIComponent(f))).json();
 list.forEach((e,i)=>{const o=el('option',null,`${e.time}  ${e.Reason}${i===0?'  (current)':''}`);o.value=e.Name;v.append(o)})}
async function restore(){const f=document.getElementById('hfile').value,v=document.getElementById('hver').value;if(!f||!v)return;
 if(!confirm(`Restore ${f} to the version from ${v.slice(0,15)}?\nThe current version stays in the history, so this can be undone.`))return;
 const r=await (await fetch(`/restore?file=${encodeURIComponent(f)}&entry=${encodeURIComponent(v)}`,{method:'POST'})).json();
 flash(r.error?'Restore failed: '+r.error:'Restored');built=false;loadHistory()}
async function tick(){try{const s=await (await fetch('/state')).json();
 const ca=document.getElementById('ca');ca.textContent='Translation assist (dampeners) '+s.caLabel;ca.className='assist '+(s.ca?'on':'off');
 const ro=document.getElementById('rot');ro.textContent='Rotation assist '+(s.rot?'ON':'OFF');ro.className='assist '+(s.rot?'on':'off');
 const gy=document.getElementById('gyro');gy.style.display=s.gyroMode==='Target-based'?'block':'none';
 gy.textContent="This cockpit uses Target-based gyro mode. While the plugin flies, the mouse only looks around (the view turns with the ship; CenterView puts it back on the nose) and never steers.";
 const caps=document.getElementById('caps');caps.innerHTML='';if(s.ship.Piloting){for(const t of [`Linear accel: ${s.ship.Accel}`,`Turn accel: ${s.ship.TurnAccel}`,`CA-on top turn rate: ${s.ship.TurnRateMax}`,`Game limits: speed ${s.ship.SpeedLimit.toFixed(0)} m/s · turn ${s.ship.AngularLimit.toFixed(2)} rad/s`])caps.append(el('div',null,t))}
 const sh=s.ship;document.getElementById('ship').textContent=sh.Piloting?`Speed ${sh.Speed.toFixed(1)} m/s · turn ${sh.AngularSpeed.toFixed(2)} rad/s · mass ${(sh.Mass/1000).toFixed(1)} t · gravity ${sh.Gravity.toFixed(2)} m/s² · gyro ${sh.MaxTorque.toFixed(0)} N·m · force ${sh.Force}`:'Not piloting a ship (sit in a cockpit).';
 document.getElementById('focus').textContent=s.focused?'':'Game window not focused: keyboard binds paused (controllers still work).';
 const c=document.getElementById('cmds');c.innerHTML='';for(const [k,v] of Object.entries(s.commands))c.append(bar(k,v));if(s.throttle)c.append(bar('Throttle (held)',s.throttle));
 const d=document.getElementById('devs');d.innerHTML='';if(!s.devices.length)d.append(el('div','muted','No controllers found. Plug one in; it appears within 3 seconds.'));
 const pr=document.getElementById('prof');const want=JSON.stringify(s.deviceSets);if(pr.dataset.list!==want){pr.innerHTML='';for(const ds of s.deviceSets){const o=el('option',null,ds.Error?`${ds.Id} (can't be read)`:ds.Name);o.value=ds.Id;o.disabled=!!ds.Error;pr.append(o)}pr.dataset.list=want}
 if(document.activeElement!==pr)pr.value=s.activeId;
 document.getElementById('flying').textContent=s.flying?'controller connected: the plugin flies':'no controller from this device set: vanilla';
 document.getElementById('problems').textContent=s.problems.join('\n');
 document.getElementById('setTitle').innerHTML='';document.getElementById('setTitle').append(s.activeName||'(no device set)',' ',el('span','muted',`devicesets/${s.activeId}.json`));
 if(builtFor!==s.activeId){built=false;builtFor=s.activeId}
 const hf=document.getElementById('hfile');const hw=s.historyFiles.map(h=>h.file+(h.unreadable?'!':'')).join('\n');if(hf.dataset.list!==hw){const cur=hf.value;hf.innerHTML='';for(const h of s.historyFiles){const o=el('option',null,h.file+(h.unreadable?' (unreadable)':''));o.value=h.file;hf.append(o)}hf.dataset.list=hw;if(cur&&s.historyFiles.some(h=>h.file===cur))hf.value=cur;hf.dataset.stamp=s.configStamp;loadHistory()}else if(hf.dataset.stamp!==s.configStamp){hf.dataset.stamp=s.configStamp;loadHistory()}
 for(const dev of s.devices){const w=el('div','dev');const nm=el('div',null,dev.friendly||dev.Name);
  if(dev.UsbId){const rn=el('button','alt small','Rename');rn.dataset.usb=dev.UsbId;rn.dataset.cur=dev.friendly||'';rn.dataset.win=dev.Name;nm.append(' ',rn)}
  w.append(nm,el('small',null,`${dev.friendly?'Windows name: '+dev.Name+' · ':''}${dev.Kind}${dev.SameNameIndex?' #'+(dev.SameNameIndex+1):''}${dev.UsbId?' · '+dev.UsbId:''} · ${dev.Id}`));
  for(const a of dev.axes)w.append(bar(a.n,a.v,a.n==='LT'||a.n==='RT'));w.append(el('div','pressed',dev.pressed.length?'Pressed: '+dev.pressed.join(', '):''));d.append(w)}
 if(!built)buildTune(s.tuning);else for(const f of s.tuning){const i=document.getElementById('t_'+f.name);if(i&&document.activeElement!==i){if(f.kind==='bool')i.checked=f.value;else i.value=f.value}}
 document.getElementById('files').textContent=`Your files (bindings, settings, device sets, history): ${s.folder}`;
}catch(e){document.getElementById('ship').textContent='Lost contact with the game.'}}
// The device list is rebuilt every tick, so listen on its container (mousedown, before the rebuild can eat the click).
document.getElementById('devs').addEventListener('mousedown',e=>{const b=e.target.closest('button[data-usb]');if(!b)return;e.preventDefault();
 const n=prompt(`Friendly name for ${b.dataset.win} (${b.dataset.usb}).\nShown everywhere and usable as a binding's "Device". Leave empty to clear.`,b.dataset.cur);
 if(n!==null)fetch(`/rename?usb=${encodeURIComponent(b.dataset.usb)}&name=${encodeURIComponent(n)}`,{method:'POST'})});
setInterval(tick,150);tick();
</script></body></html>
""";
}
