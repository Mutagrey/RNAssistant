'use strict';
const assert = require('node:assert/strict');
const {withPreviewPage} = require('./preview-session');
(async () => {
  await withPreviewPage(async ({page, errors}) => {
    page.setDefaultTimeout(6000);
    await page.setViewportSize({width:1280,height:900});
    await page.waitForFunction(() => state.activeChatId === 'preview-chat' && !state.initializePromise);
    await page.evaluate(() => {
      const original = send;
      window.localProbe = {calls:[], pages:new Map(), pending:[], targets:0};
      window.send = (type, payload, ...rest) => {
        if (!['browserCommand','readBrowserSource','queryNavigationSuggestions','getProjectChats','cancelRequest'].includes(type)) return original(type,payload,...rest);
        const p = localProbe;p.calls.push({type,...structuredClone(payload)});
        if (type === 'cancelRequest') return Promise.resolve({cancelled:true});
        if (type === 'getProjectChats') { const result={projects:[{workspaceId:'other',name:'Другой проект',rootPath:'/other',available:true,chats:[{Id:'other-chat',Title:'Чат другого проекта'}]}]}; return p.deferChats ? new Promise(resolve => p.finishChats=()=>resolve(result)) : Promise.resolve(result); }
        if (type === 'queryNavigationSuggestions') return new Promise(resolve => p.pending.push(() => resolve({requestGeneration:payload.requestGeneration,
          items:[{title:payload.prefix,displayLocator:'/projects/project/source/'+payload.prefix+'.html'}]})));
        if (type === 'readBrowserSource') {
          const result={target:p.pages.values().next().value.target,files:['index.html','second.html','styles/site.css'],path:payload.path||'index.html',
            text:'<h1>Exact source '+(payload.path||'index.html')+'</h1>',offset:0,totalCharacters:40,revision:'sha256',requestGeneration:payload.requestGeneration};
          if (payload.path==='second.html') {
            const pending=new Promise(resolve=>p.finishSource=()=>resolve(result)); pending.requestId='slow-source'; return pending;
          }
          return Promise.resolve(result);
        }
        let value = p.pages.get(payload.browserTabId);
        if (payload.action === 'Open') {
          value = {browserTabId:payload.browserTabId,operationId:payload.operationId,sessionId:'session-'+(++p.targets),ownerScope:payload.ownerScope,
            chatBound:!!payload.ownerScope.chatId&&payload.bindChat!==false,revision:1,documentGeneration:1,attached:false,status:'Unavailable',reason:'NativeUnavailable',url:payload.locator,title:'Local source',message:RNAssistantBrowser.unavailable,
            target:{kind:'WorkspaceHtmlProject',state:'Ready',ownerScope:payload.ownerScope,workspaceId:'project',capabilities:{source:true}}};p.pages.set(payload.browserTabId,value);
        } else if (payload.action === 'Close') {value.status='Closed';p.pages.delete(payload.browserTabId);}
        else if (payload.sessionId !== value.sessionId) throw new Error('Stale session');
        else if (payload.action === 'Attach') value.attached=true;
        else if (payload.action === 'NavigateUser') { if (!payload.locator.startsWith('/')) return Promise.reject(new Error('Укажите локальный адрес Browser.'));
          value.url=payload.locator;value.documentGeneration++;value.canGoBack=true;
          if(payload.locator.startsWith('/projects/other/')) {value.chatBound=false;value.ownerScope={kind:'Workspace',scopeId:'other',chatId:null};value.target.ownerScope=value.ownerScope;value.target.workspaceId='other';}
        }
        else if (payload.action === 'Bind') { value.chatBound=true;value.ownerScope=payload.binding;value.target.ownerScope=payload.binding;value.documentGeneration++; }
        else if (payload.action === 'Reload') value.documentGeneration++;
        else if (payload.action === 'Home') {value.url='/';value.status='Home';value.documentGeneration++;}
        value.revision++;return Promise.resolve(structuredClone(value));
      };
      const openConversation = RNAssistantConversationPanel.open;
      RNAssistantConversationPanel.open = function(target,...rest) { if(target.workspaceId==='other'){localProbe.openedChat=target;return true;} return openConversation.call(this,target,...rest); };
      RNAssistantBrowser.open('/projects/project/source/index.html',{kind:'Workspace',scopeId:'project',chatId:'source-chat'}, {browserTabId:'tab-one'});
    });
    const root=page.locator('section[aria-label="Browser"]:visible');
    await root.locator('.browser-document-source').getByText('<h1>Exact source index.html</h1>',{exact:false}).waitFor();
    const fileNavigation=root.locator('.browser-file-navigation');
    await root.getByRole('button',{name:'Показать дерево материала',exact:true}).click();
    await fileNavigation.waitFor();
    assert.equal(await fileNavigation.locator('[role="treeitem"][aria-selected]').count(),3,'every source file is listed once in the shared sidebar tree');
    assert.equal(await fileNavigation.locator('[role="treeitem"][aria-selected="true"]').getAttribute('aria-label'),'index.html');
    assert.equal(await root.locator('.browser-object-content > select').count(),0,'the source file list is not duplicated above the viewer');
    await page.evaluate(()=>{localProbe.tree=document.querySelector('.browser-file-navigation [role="tree"]');localProbe.editor=document.querySelector('.browser-document-source .CodeMirror');});
    const second=fileNavigation.getByRole('treeitem',{name:'second.html',exact:true});
    await second.click();await second.click();
    await fileNavigation.getByRole('treeitem',{name:'index.html',exact:true}).click();
    await page.evaluate(async()=>{localProbe.finishSource();await new Promise(requestAnimationFrame);});
    assert.equal(await root.locator('.browser-document-source').getByText('<h1>Exact source index.html</h1>',{exact:false}).count(),1,'returning to the displayed file rejects the late source');
    assert.equal(await page.evaluate(()=>localProbe.calls.filter(c=>c.type==='readBrowserSource'&&c.path==='second.html').length),1,'repeated clicks share the pending source read');
    assert.equal(await page.evaluate(()=>localProbe.calls.filter(c=>c.type==='cancelRequest'&&c.requestId==='slow-source').length),1,'superseded read is cancelled once');
    await fileNavigation.getByRole('treeitem',{name:'styles/site.css',exact:true}).click();
    await root.locator('.browser-document-source').getByText('<h1>Exact source styles/site.css</h1>',{exact:false}).waitFor();
    assert.equal(await page.evaluate(()=>localProbe.tree===document.querySelector('.browser-file-navigation [role="tree"]')&&
      localProbe.editor===document.querySelector('.browser-document-source .CodeMirror')&&!!localProbe.editor),true,'file navigation reuses the file tree and CodeMirror');
    assert.equal(await fileNavigation.locator('[role="treeitem"][aria-selected="true"]').getAttribute('aria-label'),'styles/site.css');
    await fileNavigation.getByRole('treeitem',{name:'index.html',exact:true}).click();
    await root.locator('.browser-document-source').getByText('<h1>Exact source index.html</h1>',{exact:false}).waitFor();
    assert.equal(await page.evaluate(() => localProbe.calls.filter(c=>c.action==='Open').length),1);
    assert.equal(await page.evaluate(() => localProbe.calls.find(c=>c.action==='Open').ownerScope.chatId),'source-chat');
    assert.ok(await page.evaluate(() => localProbe.calls.some(c=>c.action==='Attach')));
    assert.equal(await root.locator('iframe').count(),0,'unqualified content never executes in a Shell iframe');
    await root.getByRole('button',{name:'Найти в материале',exact:true}).click();
    await root.locator('.material-surface-search-input').fill('Exact');
    await root.locator('.material-surface-search-status').getByText(/из/).waitFor();
    await page.keyboard.press('Escape');
    const address=root.getByRole('combobox',{name:'Адрес материала'});
    await address.focus();
    assert.equal(await root.locator('.preview-surface-actions').isVisible(),false,'address focus yields the row to history and suggestions');
    assert.equal(await page.evaluate(()=>localProbe.calls.filter(c=>c.type==='queryNavigationSuggestions').length),0,'address focus never starts a catalog scan');
    assert.equal(await root.getByRole('button',{name:'Копировать адрес',exact:true}).count(),0,'exact address copy control is removed');
    await address.blur();
    await address.fill('old');await page.waitForFunction(()=>localProbe.pending.length===1);
    await address.fill('new');await page.waitForFunction(()=>localProbe.pending.length===2);
    await page.evaluate(()=>{const value=localProbe.pages.get('tab-one');value.title='Обновлено';value.revision++;RNAssistantBrowser.apply(structuredClone(value));});
    await page.evaluate(() => {localProbe.pending.splice(0).reverse().forEach(resolve=>resolve());});
    await root.locator('.preview-surface-completion').getByRole('option').filter({hasText:'new'}).waitFor();
    assert.equal(await root.locator('.preview-surface-completion').getByRole('option').count(),1,'stale completion cannot replace latest query');
    await address.press('ArrowDown');await address.press('Enter');
    await page.waitForFunction(() => localProbe.calls.some(c=>c.action==='NavigateUser'&&c.locator.endsWith('/new.html')));
    await address.fill('https://example.com');await address.press('Enter');
    await root.getByRole('alert').filter({hasText:'локальный'}).waitFor();
    assert.equal(await address.inputValue(),'/projects/project/source/new.html','refusal restores committed address');
    await page.evaluate(() => RNAssistantDockWorkspace.show('settings'));
    await page.evaluate(() => RNAssistantDockWorkspace.openTarget({view:'browser',browserTabId:'tab-one',ownerScope:{kind:'Workspace',scopeId:'project',chatId:'source-chat'},locator:'/projects/project/source/index.html'}));
    assert.equal(await page.evaluate(() => localProbe.calls.filter(c=>c.action==='Open').length),1,'hide/show preserves session');
    await root.getByRole('button',{name:'Обновить предпросмотр',exact:true}).click();
    await root.locator('.browser-document-source').getByText('Exact source index.html',{exact:false}).waitFor();
    await address.fill('/projects/other/source/index.html');await address.press('Enter');
    await page.waitForFunction(()=>!localProbe.pages.get('tab-one').chatBound);
    assert.equal(await root.locator('.browser-control').count(),0,'manual-control banner is removed');
    assert.equal(await page.evaluate(()=>localProbe.calls.filter(c=>c.action==='Bind').length),0,'manual navigation never binds the selected chat');
    if (process.env.BROWSER_SCREENSHOT) await page.screenshot({path:process.env.BROWSER_SCREENSHOT+'-wide.png'});
    await root.getByRole('button',{name:'Действия страницы',exact:true}).click();
    await page.getByRole('menuitem',{name:'Связать с другим чатом…',exact:true}).click();
    await page.getByRole('menuitem',{name:'Чат другого проекта',exact:true}).click();
    await page.waitForFunction(()=>localProbe.openedChat?.sessionId==='other-chat');
    assert.equal(await page.evaluate(()=>localProbe.calls.find(c=>c.action==='Bind').binding.scopeId),'other');
    assert.equal(await root.getByText('Без привязки к чату · выберите «Обсудить»',{exact:true}).count(),0);
    await address.fill('/projects/other/source/second.html');await address.press('Enter');
    await page.waitForFunction(()=>!localProbe.pages.get('tab-one').chatBound);
    assert.equal(await root.locator('.browser-control').count(),0,'manual-control banner stays absent');
    await page.setViewportSize({width:420,height:800});await page.evaluate(()=>{document.documentElement.style.zoom='1.25';});
    await page.waitForTimeout(200);
    const sizes=await root.evaluate(el=>({width:el.clientWidth,scroll:el.scrollWidth,right:el.getBoundingClientRect().right,viewport:innerWidth}));
    assert.ok(sizes.scroll<=sizes.width+1 && sizes.right<=sizes.viewport+1,JSON.stringify(sizes));
    if (process.env.BROWSER_SCREENSHOT) await page.screenshot({path:process.env.BROWSER_SCREENSHOT+'-narrow.png'});
    await page.evaluate(()=>localProbe.deferChats=true);
    await root.getByRole('button',{name:'Действия страницы',exact:true}).click();
    await page.getByRole('menuitem',{name:'Связать с другим чатом…',exact:true}).click();
    await page.waitForFunction(()=>!!localProbe.finishChats);
    await page.evaluate(()=>{const value=localProbe.pages.get('tab-one');value.documentGeneration++;value.revision++;RNAssistantBrowser.apply(structuredClone(value));localProbe.finishChats();});
    await page.waitForTimeout(80);
    assert.equal(await page.getByRole('menu',{name:'Связать страницу с чатом'}).count(),0,'late chat choices cannot bind a different page generation');
    assert.ok(await page.evaluate(()=>localStorage.getItem('rnassistant.ui.dock.s1.v1').includes('"chatBound":false')),'restored unbound pages do not regain old agent access');

    await page.evaluate(() => {
      const page = localProbe.pages.get('tab-one');
      const closed = { ...page, status: 'Closed', closeTab: true, revision: page.revision + 1 };
      RNAssistantBrowser.apply({ ...closed, sessionId: 'expired' });
      RNAssistantBrowser.apply({ ...closed, documentGeneration: page.documentGeneration - 1 });
      RNAssistantBrowser.apply({ ...closed, revision: page.revision - 1 });
    });
    assert.ok(await page.evaluate(() => RNAssistantDockWorkspace.getView('browser:tab-one')?.route().sessionId),
      'late close cannot detach the current page');
    await page.evaluate(()=>RNAssistantDockWorkspace.close('browser:tab-one'));
    await page.waitForFunction(()=>localProbe.calls.some(c=>c.action==='Close'));
    assert.deepEqual(errors,[]);
    console.log(JSON.stringify({status:'pass',sizes}));
  });
})().catch(error=>{console.error(error);process.exitCode=1;});
