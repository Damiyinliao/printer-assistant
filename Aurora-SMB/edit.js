(() => {
  'use strict';
  const root = 'http://192.168.1.50/wcd/';
  if (window !== top || location.origin + location.pathname !== root + 'a_abbr.xml') return;
  const html = tag => document.createElementNS('http://www.w3.org/1999/xhtml', tag);
  const xsl = 'http://www.w3.org/1999/XSL/Transform';
  const parse = text => {
    const doc = new DOMParser().parseFromString(text, 'application/xml');
    if (doc.querySelector('parsererror')) throw Error('打印机返回的 XML 格式不正确');
    return doc;
  };
  async function get(name, options = {}) {
    if (!/^[\w.-]+\.(xml|xsl|cgi)$/.test(name)) throw Error('资源路径不符合预期');
    const r = await fetch(root + name, { mode: 'same-origin', redirect: 'error',
      signal: AbortSignal.timeout(18000), ...options });
    if (!r.ok) throw Error(name + ' 加载失败');
    return parse(await r.text());
  }
  // Expand the device's includes locally. The JS XSLT engine does not have
  // to fetch the one-use document or resolve relative paths in a detached DOM.
  async function loadSheet(name, depth = 0) {
    if (depth > 3) throw Error('模板嵌套异常');
    const doc = await get(name);
    if (doc.documentElement.namespaceURI !== xsl) throw Error('无法读取样式表 ' + name);
    for (const inc of [...doc.getElementsByTagNameNS(xsl, 'include')]) {
      const child = await loadSheet(inc.getAttribute('href'), depth + 1);
      inc.replaceWith(...child.documentElement.childNodes);
    }
    return doc;
  }
  async function render(source, isNew) {
    const style = await loadSheet('a_abbr_edit.xsl');
    // Firmware 11 renders all registration forms together. Its unused LDAP
    // template fails in the polyfill even when LDAP isn't selectable.
    if (isNew && !document.querySelector('#NewForm input[name="R_SEL"][value="Ldap"]')) {
      style.querySelector('#AC_EDI #Ldaps')?.remove();
    }
    const lang = source.querySelector('Common > LangNo')?.textContent;
    const pref = await get('preference.xml');
    const files = { Lang: 'Scan', LangCo: 'Common', LangFl: 'Flash', LangSy: 'System', LangError: 'ErrorMessage' };
    const aux = source.documentElement.appendChild(source.createElement('LocalResources'));
    const refs = new Map();
    for (const name of ['preference.xml','v_scansetting.xml','default.xml','flash_statuslink.xml','userinfo.xml','trackinfo.xml', ...Object.keys(files)]) {
      const path = files[name] ? [...pref.querySelectorAll('File > ' + files[name] + ' > FileName')]
        .find(n => n.getAttribute('name') === lang)?.textContent : name;
      if (!path || (files[name] && !/^lang_[\w-]+\.xml$/.test(path))) throw Error('无法确定语言资源 ' + name);
      const data = name === 'preference.xml' ? pref : await get(path);
      const id = 'R' + refs.size;
      aux.appendChild(source.createElement(id)).appendChild(source.importNode(data.documentElement, true));
      refs.set(name, '/MFP/LocalResources/' + id);
    }
    for (const node of style.querySelectorAll('[select]')) {
      const expr = node.getAttribute('select');
      if (!expr.includes('document(')) continue;
      node.setAttribute('select', expr.replace(/document\(([^)]+)\)/g, (_, key) => {
        const name = key.replace(/['"$]/g,'');
        if (name === 'a_abbr_edit.xml') return '';
        if (!refs.has(name)) throw Error('未知的 XML 引用');
        return refs.get(name);
      }));
    }
    const proc = new XSLTProcessor();
    proc.importStylesheet(style);
    const page = proc.transformToDocument(source);
    if (!page?.body) throw Error('XSLT 转换失败，请检查插件的 JavaScript API 设置');
    return page;
  }
  async function loadForm(form, func, fields) {
    if (typeof XSLTProcessor !== 'function') throw Error('请为此站点开启 XSLTProcessor');
    if (!form || form.action !== root + 'scan.cgi' || form.method !== 'post') throw Error('请重新进入管理员通讯簿');
    // Request only a form. Never resubmit a registration, save or delete.
    const body = new URLSearchParams(new FormData(form));
    body.set('func', func);
    for (const [key, value] of Object.entries(fields)) body.set(key, value);
    const reply = await get('scan.cgi', { method: 'POST', body,
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' } });
    if (reply.querySelector('RedirectUrl')?.textContent !== 'a_abbr_edit.xml') throw Error('未获得通讯簿表单，请检查管理员登录状态');
    const delay = Number(reply.querySelector('Interval')?.textContent) || 100;
    await new Promise(resolve => setTimeout(resolve, Math.min(5000, Math.max(100, delay))));
    return get('a_abbr_edit.xml', { cache: 'no-store' });
  }
  async function openRegistration() {
    const form = document.getElementById('C_ABR_NW');
    const selected = document.querySelector('#NewForm input[name="R_SEL"]:checked');
    if (form?.querySelector('#H_NEW_NEW')?.value !== 'new' || !selected || !/^[a-z]+$/i.test(selected.value)) {
      throw Error('未识别新注册入口，请重新打开管理员通讯簿');
    }
    const source = await loadForm(form, 'PSL_AC_ABR_NEW', { S_SMO: selected.value });
    const list = source.querySelector('Address > AbbrList');
    if (list?.querySelector('NewEdit')?.textContent !== 'On' || list.querySelector('Abbr') ||
        list.querySelector('SendMode')?.textContent !== selected.value) {
      throw Error('未返回空白注册表单，已停止显示');
    }
    const page = await render(source, true);
    const smb = page.querySelector('#Smbs #AC_A_SMB_PT');
    if (!smb?.querySelector('#AC_A_SMB_TYPE option[value="SmbSend"]') ||
        ['NAM','HOS','DIR','LOG'].some(key => smb.querySelector('#AC_A_SMB_' + key)?.value !== '')) {
      throw Error('未找到完整的空白 SMB 表单');
    }
    showPage(page, '震旦通讯簿新注册', true);
  }
  async function openEditor(num, name) {
    const form = document.getElementById('C_ABR_ED');
    if (!form?.querySelector('#AC_ABRH_FNC')) throw Error('请重新进入管理员通讯簿');
    const source = await loadForm(form, 'PSL_AC_ABR_EDI', { H_NUM: num });
    const record = source.querySelector('Address > AbbrList > Abbr');
    if (!record?.querySelector('SmbMode') || record.querySelector('Name')?.textContent !== name ||
        Number(record.querySelector('AbbrNo')?.textContent) !== Number(num)) throw Error('联系人不匹配，已停止显示');
    const page = await render(source, false);
    const smb = record.querySelector('SmbMode');
    for (const [field, value] of [['NAM', name], ['HOS', smb.querySelector('Host')?.textContent],
        ['DIR', smb.querySelector('Folder')?.textContent], ['LOG', smb.querySelector('User')?.textContent]]) {
      if (page.getElementById('AC_A_SMB_' + field + num)?.value !== value) throw Error('编辑表单字段不匹配');
    }
    showPage(page, '震旦 SMB 编辑');
  }
  function pasteScan(event) {
    if (event.target.id !== 'AC_A_SMB_NAM') return;
    const lines = event.clipboardData?.getData('text/plain')?.trim().split(/\r?\n/);
    if (lines?.length !== 5 || !lines[4].startsWith('共享路径')) return;
    event.preventDefault();
    const fields = ['NAM','HOS','DIR','LOG'].map(k => event.target.ownerDocument.getElementById('AC_A_SMB_' + k));
    const values = [/^名称 +(.+)$/, /^主机地址 +(\S+) +（勾选「输入主机名称」）$/, /^文件路径 +(.+)$/, /^用户 ID +(.+)$/]
      .map((pattern,i) => lines[i].match(pattern)?.[1]?.trim());
    if (values.some((v,i) => !v || !fields[i] || fields[i].value || fields[i].disabled || fields[i].readOnly ||
        (fields[i].maxLength > 0 && v.length > fields[i].maxLength)) ||
        values[0] === '（在打印机通讯簿中填写）' ||
        lines[4].slice(4).trim() !== '\\\\' + values[1] + '\\' + values[2]) {
      alert('请先在共享助手中填全显示名称、电脑名称、共享名称和扫描账号，再粘贴到空白 SMB 表单。已有内容不会被覆盖。');
      return;
    }
    fields.forEach((f,i) => { f.value = values[i]; });
    alert('已填入四项，尚未保存。请勾选「输入主机名称时，设置为ON」，核对主机地址和文件路径，输入扫描账号密码后再确认。');
  }
  function showPage(page, title, registration = false) {
    const frame = html('iframe');
    frame.title = title;
    frame.style.cssText = 'position:fixed;inset:0;width:100%;height:100%;z-index:2147483646;border:none;background:white';
    const base = page.createElement('base');
    base.href = root;
    page.head.prepend(base);
    // After the printer returns to the list, leave the embedded editor so
    // subsequent edits use the top-level click listener and a fresh list.
    frame.addEventListener('load', () => {
      const uri = frame.contentDocument?.URL;
      if (registration && uri === 'about:srcdoc') frame.contentDocument.addEventListener('paste',pasteScan,true);
      if (uri === root + 'a_abbr.xml' || uri === root + 'top_menu.xml') location.replace(uri);
    });
    frame.srcdoc = '<!doctype html>' + page.documentElement.outerHTML;
    document.body.appendChild(frame);
  }
  let busy = false;
  window.addEventListener('click', async event => {
    const button = event.target.closest?.('input[type=button]');
    const action = button?.getAttribute('onclick') || '';
    const isNew = button?.id === 'Regist' && /^\s*abbr_f\.setNewEdit\('AC_ABR',\s*\d+\);?\s*$/.test(action);
    const match = action.match(/^\s*abbr_f\.setEdit\('AC_ABR','(\d+)'\);?\s*$/);
    const cells = button?.closest('tr')?.cells;
    if (!isNew && (!match || !cells?.[2] || cells[1].textContent.trim() !== 'SMB' || cells[0].textContent.trim() !== match[1])) return;
    event.preventDefault();
    event.stopImmediatePropagation();
    if (busy) return;
    busy = true;
    const status = html('div');
    status.textContent = isNew ? '正在打开新注册表单…' : '正在读取 SMB 编辑页面…';
    status.style.cssText = 'position:fixed;top:10px;left:40%;z-index:2147483647;padding:12px;background:#125562;color:white';
    document.body.appendChild(status);
    try {
      if (isNew) await openRegistration();
      else await openEditor(match[1], cells[2].textContent.trim());
    }
    catch (e) { alert('通讯簿兼容助手：' + e.message); }
    finally { status.remove(); busy = false; }
  }, true);
})();
