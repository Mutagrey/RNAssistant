using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;
using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;

namespace RNAssistant.Office.WebView
{
    // Command-only transport in the shared isolated local environment. No Shell frames
    // or bridge access; the command controller never binds an Office session.
    public sealed class PluginWebViewHost : IPluginCommandExecutor, IPluginProjectPicker, IDisposable
    {
        private readonly PluginApplicationService _service;
        private readonly LocalBrowserEnvironment _environment;
        private readonly IntPtr _parent;
        private readonly string _assets;
        private readonly SynchronizationContext _ui;
        private readonly List<Transport> _transports = new List<Transport>();
        private readonly HashSet<Task> _runs = new HashSet<Task>();
        private bool _closed;
        public Task Drained { get; private set; } = Task.CompletedTask;
        internal PluginWebViewHost(PluginApplicationService service, IntPtr parent, string webRoot, LocalBrowserEnvironment environment)
        {
            _environment=environment; _service=service; _parent=parent; _assets=Path.Combine(webRoot,"plugin-host");
            _ui=SynchronizationContext.Current ?? throw new InvalidOperationException("UI dispatcher required.");
            service.Executor=this; service.ProjectPicker=this;
        }
        public Task<PluginDataSelection> PickAsync(CancellationToken token)
        {
            return OnUi(async () => {
                token.ThrowIfCancellationRequested();
                using(var dialog=new FolderBrowserDialog { Description="Выберите отдельную папку данных плагина. Плагин сможет читать и изменять файлы только в этой папке.", ShowNewFolderButton=true })
                { return dialog.ShowDialog()==DialogResult.OK ? new PluginDataSelection {RootPath=dialog.SelectedPath,Writable=true} : null; }
            });
        }
        public Task<string> ExecuteAsync(PluginInstance operation, PluginCommandDefinition command, string argumentsJson, CancellationToken token, Action<string> progress)
        {
            Task<string> run;
            lock (_runs)
            {
                if (_closed) throw new ObjectDisposedException(nameof(PluginWebViewHost));
                run = OnUi(() => ExecuteOnUi(operation,command,argumentsJson,token,progress));
                _runs.Add(run);
            }
            run.ContinueWith(done=>{lock(_runs)_runs.Remove(done);},TaskScheduler.Default);
            return run;
        }
        private async Task<string> ExecuteOnUi(PluginInstance operation, PluginCommandDefinition command, string argumentsJson, CancellationToken token, Action<string> progress)
        {
            if(_closed) throw new ObjectDisposedException(nameof(PluginWebViewHost));
            CoreWebView2Controller controller=null; Transport transport=null; LocalBrowserEnvironment.Lease lease=null;
            var completion=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(token.Register(() => completion.TrySetCanceled()))
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    lease=await _environment.AcquireAsync(); var environment=lease.Environment;
                    var options=environment.CreateCoreWebView2ControllerOptions(); options.ProfileName="RNAssistantLocal"; options.IsInPrivateModeEnabled=true;
                    controller=await environment.CreateCoreWebView2ControllerAsync(_parent,options);
                    token.ThrowIfCancellationRequested();
                    if(_closed) throw new OperationCanceledException();
                    controller.IsVisible=false; controller.Bounds=new Rectangle(0,0,1,1);
                    var core=controller.CoreWebView2;
                    transport=new Transport(_service,core,_assets,operation,_environment); _transports.Add(transport);
                    var entry=operation.Origin+"/.host/runner.html";
                    core.NavigationStarting+=(s,e)=> { if(e.Uri!=entry) {e.Cancel=true;completion.TrySetException(new PluginException("plugin_navigation_denied","Command navigation denied."));} };
                    core.NavigationCompleted+=(s,e)=> { if(!e.IsSuccess) completion.TrySetException(new PluginException("plugin_load_failed","Command host failed to load.")); };
                    core.ProcessFailed+=(s,e)=>completion.TrySetException(new PluginException("plugin_process_failed","Command browser process failed."));
                    core.FrameNavigationStarting+=(s,e)=>e.Cancel=true;
                    core.NewWindowRequested+=(s,e)=>e.Handled=true;
                    core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
                    core.DownloadStarting+=(s,e)=>e.Cancel=true;
                    core.ScriptDialogOpening+=(s,e)=>e.Accept();
                    var ready=false;
                    core.WebMessageReceived+=async (s,e)=> {
                        try
                        {
                            if(e.Source!=entry || completion.Task.IsCompleted) return;
                            var envelope=Decode<PluginWorkerEnvelope>(e.TryGetWebMessageAsString());
                            switch(envelope.Type)
                            {
                                case "ready":
                                    if(ready) throw new PluginException("plugin_protocol_invalid","Repeated command start."); ready=true;
                                    core.PostWebMessageAsJson(JsonConvert.SerializeObject(new PluginWorkerStart {Entry=command.Entry,Command=command.Id,ArgumentsJson=argumentsJson})); break;
                                case "rpc":
                                    var response=await Task.Run(()=>_service.DispatchAsync(operation,envelope.Request,token));
                                    if(!completion.Task.IsCompleted) core.PostWebMessageAsJson(JsonConvert.SerializeObject(response)); break;
                                case "progress": if(ready) progress?.Invoke((envelope.Message ?? "").Substring(0,Math.Min(2000,(envelope.Message ?? "").Length))); break;
                                case "complete": if(!ready) throw new PluginException("plugin_protocol_invalid","Command did not start."); completion.TrySetResult(envelope.Json); break;
                                case "failed": completion.TrySetException(new PluginException("plugin_command_failed",envelope.Message ?? "Command failed.")); break;
                                default: throw new PluginException("plugin_protocol_invalid","Unknown worker message.");
                            }
                        }
                        catch(Exception error) { completion.TrySetException(error); }
                    };
                    core.Settings.IsWebMessageEnabled=true; core.Settings.AreHostObjectsAllowed=false;
                    core.Settings.AreDefaultScriptDialogsEnabled=false;core.Settings.AreDevToolsEnabled=false;
                    core.Settings.IsPasswordAutosaveEnabled=false;core.Settings.IsGeneralAutofillEnabled=false;
                    core.Navigate(entry);
                    return await completion.Task;
                }
                finally
                {
                    // Closing the controller terminates Worker execution independently
                    // of JS cooperation; native file operations drain before completion.
                    if (transport != null) { _transports.Remove(transport); transport.Dispose(); }
                    try { controller?.Close(); }
                    finally
                    {
                        try { if (transport != null) await transport.Drained; }
                        finally { lease?.Dispose(); }
                    }
                }
            }
        }
        private Task<T> OnUi<T>(Func<Task<T>> action)
        {
            var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ui.Post(async ignored=> {try{result.TrySetResult(await action());}catch(OperationCanceledException){result.TrySetCanceled();}catch(Exception e){result.TrySetException(e);}},null);
            return result.Task;
        }
        public void Dispose()
        {
            Task[] runs;
            lock (_runs)
            {
                if (_closed) return;
                _closed = true;
                runs = _runs.ToArray();
            }
            _service.Dispose();
            foreach(var transport in _transports.ToArray())transport.Dispose();
            Drained=Task.WhenAll(_transports.Select(value=>value.Drained).Concat(runs.Select(run=>run.ContinueWith(done=> { var observed=done.Exception; },TaskScheduler.Default))).Concat(new[]{_service.CloseAsync()}));
        }
        private static T Decode<T>(string json)
        {
            if(json==null || json.Length>1024*1024)throw new PluginException("plugin_message_limit","Plugin message exceeds its limit.");
            return JsonConvert.DeserializeObject<T>(json,new JsonSerializerSettings {MissingMemberHandling=MissingMemberHandling.Error,MaxDepth=32});
        }
        internal sealed class Transport : IDisposable
        {
            private readonly PluginApplicationService _service;
            private readonly CoreWebView2 _core;
            private readonly string _assets;
            private readonly PluginInstance _operation;
            private readonly IDisposable _route;
                private readonly HashSet<Stream> _bodies=new HashSet<Stream>();
            private readonly object _bodySync=new object();
            private long _bodyBytes;
            private int _pending;
            private readonly WebResourceDeferrals _deferrals = new WebResourceDeferrals();
            private bool _closed;
            private readonly TaskCompletionSource<bool> _drained=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public Task Drained {get{return _drained.Task;}}
            public Transport(PluginApplicationService service,CoreWebView2 core,string assets,PluginInstance operation,LocalBrowserEnvironment environment)
            {
                _service=service;_core=core;_assets=assets;_operation=operation ?? throw new ArgumentNullException(nameof(operation));
                _route=environment.Route(core,operation.Origin,args=>OnResource(core,args));
            }
            private async void OnResource(object sender,CoreWebView2WebResourceRequestedEventArgs e)
            {
                Uri uri;
                Action complete = e.GetDeferral().Complete;
                _deferrals.Add(complete, () => Reject(e, 403, "Plugin request refused"));
                _pending++;
                try
                {
                    if(_closed || _pending>64)throw new PluginException("plugin_busy","Plugin transport is unavailable.");
                    if(!Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out uri))throw new InvalidOperationException("Invalid local URL.");
                    var instance=_operation;
                    if(instance==null || instance.Token.IsCancellationRequested || uri.GetLeftPart(UriPartial.Authority)!=instance.Origin)
                        throw new PluginException("plugin_origin_denied","Unbound plugin origin.");
                    var path=Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/'); byte[] bytes; string mime;
                    var query=path.StartsWith(".data/",StringComparison.Ordinal) || path.StartsWith(".result/",StringComparison.Ordinal) ? Query(uri.Query) : null;
                    if(path.StartsWith(".result/download/",StringComparison.Ordinal) && e.Request.Method=="GET" && uri.Query.Length==0)
                    {
                        var download=await Task.Run(()=>_service.DownloadResult(instance,path.Substring(17)));
                        try
                        {
                            if (_closed) return;
                            e.Response=_core.Environment.CreateWebResourceResponse(download,200,"OK","Content-Type: application/octet-stream\r\nContent-Disposition: attachment; filename=result.canonical.json\r\nCache-Control: no-store\r\n");
                            download = null;
                        }
                        finally { download?.Dispose(); }
                        return;
                    }
                    if(path.StartsWith(".result/read/",StringComparison.Ordinal) && e.Request.Method=="GET")
                    { bytes=await Task.Run(()=>_service.ReadResult(instance,path.Substring(13),Number(query,"offset"),checked((int)Number(query,"count"))));mime="application/octet-stream"; }
                    else if(path.StartsWith(".data/read/",StringComparison.Ordinal) && e.Request.Method=="GET")
                    { bytes=await instance.ReadRangeAsync(path.Substring(11),Number(query,"offset"),checked((int)Number(query,"count")),instance.Token);mime="application/octet-stream"; }
                    else if((path.StartsWith(".data/write/",StringComparison.Ordinal) || path.StartsWith(".result/write/",StringComparison.Ordinal)) && e.Request.Method=="POST")
                    {
                        var origin=e.Request.Headers.Contains("Origin") ? e.Request.Headers.GetHeader("Origin") : null;
                        if(origin!=instance.Origin)throw new PluginException("plugin_origin_denied","Foreign write origin.");
                        using(var buffer=new MemoryStream()) {
                            var chunk=new byte[16384];int read;var content=e.Request.Content;
                            if(content==null)throw new PluginException("plugin_payload_invalid","Write body required.");
                            while((read=content.Read(chunk,0,chunk.Length))>0){if(buffer.Length+read>PluginInstance.MaximumChunkBytes)throw new PluginException("plugin_payload_limit","Chunk too large.");buffer.Write(chunk,0,read);}
                            await instance.WriteChunkAsync(path.Substring(path.StartsWith(".result/",StringComparison.Ordinal)?14:12),Number(query,"offset"),buffer.ToArray(),instance.Token);
                        }
                        bytes=new byte[0];mime="application/octet-stream";
                    }
                    else
                    {
                        if(e.Request.Method!="GET")throw new PluginException("plugin_request_denied","Only exact package GETs are allowed.");
                        if(path.StartsWith(".host/",StringComparison.Ordinal))
                        {
                            var name=path.Substring(6);
                            if(!new[]{"sdk.js","worker.js","runner.js","runner.html"}.Contains(name) || !instance.CommandOperation && name!="sdk.js")
                                throw new PluginException("plugin_request_denied","Host asset denied.");
                            bytes=PluginPackageFiles.Read(_assets,name);
                        }
                        else bytes=await Task.Run(()=>_service.ReadPackageFile(instance,path));
                        mime=PluginStore.Mime(path);
                    }
                    if(_closed)return;
                    var headers=BrowserNetworkPolicy.Headers(mime);
                    e.Response=_core.Environment.CreateWebResourceResponse(Body(bytes),200,"OK",headers);
                }
                catch(PluginException error) when(error.Code=="package_file_missing")
                {
                    if (!_closed) Reject(e, 404, "Plugin resource not found");
                }
                catch(Exception error)
                {
                    if (!_closed) Reject(e, 403, "Plugin request refused");
                    Diagnostics.RuntimeLog.Error("Plugin resource refused.",error);
                }
                finally
                {
                    try { _deferrals.Complete(complete); }
                    finally { Finished(); }
                }
            }
            private void Reject(CoreWebView2WebResourceRequestedEventArgs request, int status, string reason)
            {
                try { request.Response = _core.Environment.CreateWebResourceResponse(new MemoryStream(), status, reason, BrowserNetworkPolicy.Headers("text/plain")); }
                catch (Exception error) { Diagnostics.RuntimeLog.Error("Plugin response failed.", error); }
            }
            private Stream Body(byte[] bytes)
            {
                lock(_bodySync)
                {
                    if(bytes.Length==0)return new MemoryStream();
                    if(_bodyBytes+bytes.Length>64L*1024*1024)throw new PluginException("plugin_response_limit","Unconsumed plugin responses exceed their bound.");
                    Stream body=null;body=new ResponseBody(bytes,()=>{lock(_bodySync){if(_bodies.Remove(body))_bodyBytes-=bytes.Length;}});
                    _bodies.Add(body);_bodyBytes+=bytes.Length;return body;
                }
            }
            private static Dictionary<string,string> Query(string query)
            {
                var result=new Dictionary<string,string>();
                foreach(var item in query.TrimStart('?').Split(new[]{'&'},StringSplitOptions.RemoveEmptyEntries)){var parts=item.Split('=');if(parts.Length!=2 || result.ContainsKey(parts[0]))throw new PluginException("plugin_query_invalid","Invalid range query.");result.Add(parts[0],parts[1]);}return result;
            }
            private static long Number(Dictionary<string,string> values,string key)
            {string text;long number;if(!values.TryGetValue(key,out text)||!long.TryParse(text,out number)||number<0)throw new PluginException("plugin_range_invalid","Invalid range.");return number;}
            private void Finished(){_pending--;if(_closed && _pending==0)_drained.TrySetResult(true);}
            public void Dispose()
            {
                if(_closed)return;_closed=true;
                _deferrals.RejectAll();
                _route.Dispose();
                Stream[] bodies;lock(_bodySync)bodies=_bodies.ToArray();foreach(var body in bodies)body.Dispose();
                if(_pending==0)_drained.TrySetResult(true);
            }
        }
        private sealed class ResponseBody : MemoryStream
        {
            private Action _release;
            public ResponseBody(byte[] bytes,Action release):base(bytes,false){_release=release;}
            public override int Read(byte[] buffer,int offset,int count){var read=base.Read(buffer,offset,count);if(Position==Length)Release();return read;}
            private void Release(){Interlocked.Exchange(ref _release,null)?.Invoke();}
            protected override void Dispose(bool disposing){Release();base.Dispose(disposing);}
        }
    }
}
