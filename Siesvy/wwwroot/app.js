(() => {
  'use strict';

  const palettes = {
    'monokai-pro': ['#ff6188', '#fc9867', '#ffd866', '#a9dc76', '#78dce8', '#ab9df2'],
    'monokai-spectrum': ['#f59762', '#ffd866', '#fc618d', '#78dce8', '#a9dc76', '#ab9df2'],
    twilight: ['#ef86a4', '#efa56d', '#e7cb7d', '#a6c982', '#83d0d4', '#b9a2ed'],
    paper: ['#c34d70', '#bd693b', '#99710b', '#608340', '#397f91', '#7862bd']
  };
  const themeNames = { 'monokai-pro': 'Monokai Pro', 'monokai-spectrum': 'Spectrum', twilight: 'Twilight', paper: 'Paper' };
  const starterCsv = [
    'Order,Customer,Email,Status,Total,Placed on',
    'SV-1048,Maya Chen,maya.chen@example.com,Paid,248.00,2026-03-18',
    'SV-1049,Oliver Park,oliver.park@example.com,Processing,96.50,2026-03-18',
    'SV-1050,Sam Rivera,sam.rivera@example.com,Paid,"1,420.00",2026-03-17',
    'SV-1051,Noor Patel,noor.patel@example.com,Shipped,318.75,2026-03-17',
    'SV-1052,Jamie Brooks,jamie.brooks@example.com,Refunded,64.00,2026-03-16',
    'SV-1053,Alex Morgan,alex.morgan@example.com,Paid,512.00,2026-03-16',
    'SV-1054,Robin Lee,robin.lee@example.com,Processing,179.25,2026-03-15',
    'SV-1055,Casey Nguyen,casey.nguyen@example.com,Paid,88.00,2026-03-15'
  ].join('\n');

  const $ = (selector, root = document) => root.querySelector(selector);
  const $$ = (selector, root = document) => [...root.querySelectorAll(selector)];
  const clone = value => JSON.parse(JSON.stringify(value));
  const state = {
    columns: [], rows: [], path: null, name: 'Untitled.csv', dirty: false,
    settings: { theme: 'monokai-pro', hiddenColumns: [], wrapText: false, autoWidth: true, autoHeight: true, showRowNumbers: true, rowHeight: 24, layoutVersion: 2 },
    selected: null, sort: null, query: '', history: [], future: [], sourceBase: '', settingsTimer: null, editBase: null
  };

  function sendHost(payload) {
    if (window.external && typeof window.external.sendMessage === 'function') {
      try { window.external.sendMessage(JSON.stringify(payload)); return true; } catch (_) { return false; }
    }
    return false;
  }

  function parseCsv(text) {
    const records = [];
    let row = [], field = '', quoted = false, justClosed = false, touched = false;
    if (!text) return { columns: [], rows: [] };
    for (let i = 0; i < text.length; i++) {
      const ch = text[i];
      if (quoted) {
        if (ch === '"') {
          if (text[i + 1] === '"') { field += '"'; i++; }
          else { quoted = false; justClosed = true; }
        } else field += ch;
        touched = true;
        continue;
      }
      if (justClosed && ch !== ',' && ch !== '\r' && ch !== '\n') throw new Error(`Unexpected character after a quoted field at position ${i}.`);
      if (ch === '"') {
        if (field.length) throw new Error(`Unexpected quote in an unquoted field at position ${i}.`);
        quoted = true; touched = true;
      } else if (ch === ',') {
        row.push(field); field = ''; justClosed = false; touched = true;
      } else if (ch === '\r' || ch === '\n') {
        if (ch === '\r' && text[i + 1] === '\n') i++;
        row.push(field); records.push(row); row = []; field = ''; justClosed = false; touched = false;
      } else { field += ch; touched = true; }
    }
    if (quoted) throw new Error('The source ends inside a quoted field.');
    if (touched || field.length || justClosed || row.length) { row.push(field); records.push(row); }
    if (!records.length) return { columns: [], rows: [] };
    const width = Math.max(...records.map(record => record.length));
    const columns = records[0].slice();
    while (columns.length < width) columns.push(`Column ${columns.length + 1}`);
    const rows = records.slice(1).map(record => {
      while (record.length < width) record.push('');
      return record;
    });
    return { columns, rows };
  }

  function encodeField(value) {
    value = String(value ?? '');
    if (!/[,"\r\n]/.test(value) && value === value.trim()) return value;
    return `"${value.replaceAll('"', '""')}"`;
  }

  function serializeCsv() {
    return [state.columns, ...state.rows].map(row => row.map(encodeField).join(',')).join('\r\n');
  }

  function settingsForSidecar() {
    return {
      layoutVersion: 2,
      theme: state.settings.theme,
      hiddenColumns: [...state.settings.hiddenColumns],
      wrapText: state.settings.wrapText,
      autoWidth: state.settings.autoWidth,
      autoHeight: state.settings.autoHeight,
      showRowNumbers: state.settings.showRowNumbers,
      rowHeight: state.settings.rowHeight
    };
  }

  function localSettingsKey(name = state.name) { return `siesvy:settings:${name}`; }

  function applySettings(settings = {}) {
    const legacyLayout = !Number.isInteger(settings.layoutVersion) || settings.layoutVersion < 2;
    state.settings = {
      ...state.settings,
      ...settings,
      layoutVersion: 2,
      autoHeight: legacyLayout ? true : settings.autoHeight ?? state.settings.autoHeight,
      hiddenColumns: Array.isArray(settings.hiddenColumns) ? settings.hiddenColumns.filter(index => Number.isInteger(index) && index >= 0) : state.settings.hiddenColumns,
      rowHeight: Math.min(120, Math.max(24, Number(legacyLayout && Number(settings.rowHeight) === 36 ? 24 : settings.rowHeight) || 24))
    };
    state.settings.hiddenColumns = [...new Set(state.settings.hiddenColumns)].filter(index => index < state.columns.length);
    applyTheme();
  }

  function rememberSettings() {
    try { localStorage.setItem(localSettingsKey(), JSON.stringify(settingsForSidecar())); } catch (_) { /* private browsing can disable storage */ }
    if (state.path) {
      clearTimeout(state.settingsTimer);
      state.settingsTimer = setTimeout(() => sendHost({ action: 'save-settings', path: state.path, settings: settingsForSidecar() }), 220);
    }
  }

  function snapshot() { return { columns: clone(state.columns), rows: clone(state.rows), sort: clone(state.sort), selected: clone(state.selected) }; }
  function pushHistory(value = snapshot()) {
    state.history.push(value);
    if (state.history.length > 120) state.history.shift();
    state.future.length = 0;
    updateUndoButtons();
  }
  function restoreSnapshot(value) {
    state.columns = clone(value.columns);
    state.rows = clone(value.rows);
    state.sort = clone(value.sort);
    state.selected = clone(value.selected);
    state.settings.hiddenColumns = state.settings.hiddenColumns.filter(index => index < state.columns.length);
    setDirty(true);
    render();
  }
  function flushActiveEdit() {
    if (!state.editBase) return;
    const base = state.editBase;
    state.editBase = null;
    const current = state.rows[base.row]?.[base.column] ?? '';
    if (base.value !== current) {
      state.history.push(base.snapshot);
      if (state.history.length > 120) state.history.shift();
      state.future.length = 0;
      updateUndoButtons();
    }
  }
  function undo() {
    flushActiveEdit();
    if (!state.history.length) return;
    state.future.push(snapshot());
    restoreSnapshot(state.history.pop());
    toast('Last change undone');
    updateUndoButtons();
  }
  function redo() {
    flushActiveEdit();
    if (!state.future.length) return;
    state.history.push(snapshot());
    restoreSnapshot(state.future.pop());
    toast('Change restored');
    updateUndoButtons();
  }
  function updateUndoButtons() {
    $('#undo-button').disabled = state.history.length === 0;
    $('#redo-button').disabled = state.future.length === 0;
  }
  function setDirty(value) {
    state.dirty = value;
    $('#dirty-dot').classList.toggle('active', value);
    $('#status-label').textContent = value ? 'Unsaved changes' : (state.path ? 'All changes saved' : state.name === 'quarterly-orders.csv' ? 'Starter data' : 'New sheet');
    $('.file-status').classList.toggle('is-unsaved', value);
    $('#sync-label').textContent = value ? 'Changes not saved' : (state.path ? 'Saved to file' : 'Ready to save');
  }
  function updateHeadings() {
    const name = state.name || 'Untitled.csv';
    $('#document-name').textContent = name;
    $('#row-count-label').textContent = `${state.rows.length} ${state.rows.length === 1 ? 'row' : 'rows'}`;
    $('#column-count-label').textContent = `${state.columns.length} ${state.columns.length === 1 ? 'column' : 'columns'}`;
    $('#menu-column-count').textContent = state.columns.length;
    $('#visible-columns').textContent = `${visibleColumns().length} of ${state.columns.length} columns`;
    $('#total-size').textContent = `${new Blob([serializeCsv()]).size.toLocaleString()} B`;
  }
  function visibleColumns() { return state.columns.map((_, index) => index).filter(index => !state.settings.hiddenColumns.includes(index)); }
  function columnColor(index) {
    const colors = palettes[state.settings.theme] || palettes['monokai-pro'];
    return colors[index % colors.length];
  }
  function escapeHtml(value) { return String(value).replace(/[&<>"']/g, ch => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[ch]); }

  function highlightSource(text) {
    const output = [];
    let field = '', column = 0, quoted = false;
    const flushField = () => {
      output.push(`<span style="color:${columnColor(column)}">${escapeHtml(field)}</span>`);
      field = '';
    };
    for (let i = 0; i < text.length; i++) {
      const ch = text[i];
      if (quoted) {
        field += ch;
        if (ch === '"') {
          if (text[i + 1] === '"') field += text[++i];
          else quoted = false;
        }
      } else if (ch === '"' && field.length === 0) {
        field += ch; quoted = true;
      } else if (ch === ',') {
        flushField(); output.push('<span class="source-delimiter">,</span>'); column++;
      } else if (ch === '\r' || ch === '\n') {
        flushField();
        if (ch === '\r' && text[i + 1] === '\n') i++;
        output.push('\n'); column = 0;
      } else field += ch;
    }
    flushField();
    $('#source-highlight').innerHTML = output.join('');
  }

  function applyTheme() {
    const theme = themeNames[state.settings.theme] ? state.settings.theme : 'monokai-pro';
    state.settings.theme = theme;
    document.body.dataset.theme = theme;
    document.documentElement.style.setProperty('--row-height', `${state.settings.rowHeight}px`);
    if ($('#source-editor')) highlightSource($('#source-editor').value);
    $('#theme-picker').innerHTML = Object.entries(themeNames).map(([key, name]) => `<button class="theme-choice theme-${key} ${theme === key ? 'active' : ''}" data-theme-choice="${key}"><i></i>${name}</button>`).join('');
  }

  function updateSettingsControls() {
    $('#wrap-menu').checked = state.settings.wrapText;
    document.body.classList.toggle('wrap-text', state.settings.wrapText);
    $('#auto-width-toggle').checked = state.settings.autoWidth;
    $('#auto-height-toggle').checked = state.settings.autoHeight;
    $('#row-numbers-toggle').checked = state.settings.showRowNumbers;
    $('#row-height-range').value = state.settings.rowHeight;
    $('#row-height-value').textContent = `${state.settings.rowHeight} px`;
    $('#auto-width-menu').checked = state.settings.autoWidth;
    $('#auto-height-menu').checked = state.settings.autoHeight;
    $('#row-numbers-menu').checked = state.settings.showRowNumbers;
  }

  function columnWidth(index) {
    const longest = Math.max(String(state.columns[index] ?? '').length, ...state.rows.map(row => String(row[index] ?? '').length), 5);
    return Math.min(360, Math.max(116, longest * 7.2 + 42));
  }

  function fitCellTextareas(root = document) {
    if (!state.settings.autoHeight) return;
    $$('.cell-input', root).forEach(cell => {
      cell.style.height = 'auto';
      cell.style.height = `${Math.max(18, state.settings.rowHeight - 6, cell.scrollHeight)}px`;
    });
  }

  function render() {
    updateHeadings();
    updateSettingsControls();
    const indices = visibleColumns();
    const empty = state.columns.length === 0;
    $('#empty-state').classList.toggle('hidden', !empty);
    $('#table-scroll').classList.toggle('hidden', empty);
    $('#table-head').innerHTML = '';
    $('#table-body').innerHTML = '';
    const rowNumberHead = state.settings.showRowNumbers ? '<th class="row-number-head">#</th>' : '';
    const widths = indices.map(columnWidth);
    const totalWidth = widths.reduce((sum, value) => sum + value, 45) + 12;
    $('#column-widths').innerHTML = `${state.settings.showRowNumbers ? '<col style="width:45px">' : ''}${indices.map((index, local) => `<col style="${state.settings.autoWidth ? `width:${widths[local]}px` : 'width:auto'}">`).join('')}<col style="width:38px">`;
    const headerCells = indices.map(index => {
      const color = columnColor(index), name = state.columns[index] ?? '';
      const direction = state.sort?.column === index ? (state.sort.direction === 'asc' ? ' ↑' : ' ↓') : '';
      return `<th data-column="${index}" style="--column-ink:${color}" title="Click to sort · double-click to rename"><div class="header-wrap"><i class="header-color" style="background:${color}"></i><span class="header-name">${escapeHtml(name || `Column ${index + 1}`)}${direction}</span><span class="header-menu"><button data-move-column="${index}" data-direction="-1" title="Move left" ${index === 0 ? 'disabled' : ''}>‹</button><button data-move-column="${index}" data-direction="1" title="Move right" ${index === state.columns.length - 1 ? 'disabled' : ''}>›</button><button class="delete-column" data-delete-column="${index}" title="Delete column">×</button></span></div></th>`;
    }).join('');
    $('#table-head').innerHTML = `<tr>${rowNumberHead}${headerCells}<th class="add-head"><button id="head-add-column" title="Add column">＋</button></th></tr>`;
    const rows = state.sort ? sortedRows() : state.rows;
    $('#table-body').innerHTML = rows.map((row, displayIndex) => {
      const originalIndex = row.__originalIndex ?? displayIndex;
      const rowNumber = state.settings.showRowNumbers ? `<td class="row-number">${originalIndex + 1}</td>` : '';
      const cells = indices.map(index => `<td class="${state.selected?.row === originalIndex && state.selected?.column === index ? 'selected-cell' : ''}" style="--column-ink:${columnColor(index)}"><textarea class="cell-input" data-row="${originalIndex}" data-column="${index}" rows="1" wrap="${state.settings.wrapText ? 'soft' : 'off'}" aria-label="${escapeHtml(state.columns[index] || `Column ${index + 1}`)}, row ${originalIndex + 1}" spellcheck="false">${escapeHtml(row[index] ?? '')}</textarea></td>`).join('');
      return `<tr class="${state.settings.autoHeight ? 'auto-height' : ''}" data-original-row="${originalIndex}">${rowNumber}${cells}<td class="row-end"></td></tr>`;
    }).join('');
    $('#data-table').style.width = state.settings.autoWidth ? `max(100%, ${totalWidth}px)` : '100%';
    $('#data-table').classList.toggle('auto-height', state.settings.autoHeight);
    fitCellTextareas($('#table-body'));
    applySearch();
    updateViewCount();
    updateUndoButtons();
  }

  function sortedRows() {
    return state.rows.map((row, index) => ({ row, __originalIndex: index })).sort((left, right) => {
      const a = String(left.row[state.sort.column] ?? ''), b = String(right.row[state.sort.column] ?? '');
      const numericA = Number(a.replace(/[$,]/g, '')), numericB = Number(b.replace(/[$,]/g, ''));
      const compare = a !== '' && b !== '' && Number.isFinite(numericA) && Number.isFinite(numericB)
        ? numericA - numericB : a.localeCompare(b, undefined, { numeric: true, sensitivity: 'base' });
      return compare * (state.sort.direction === 'asc' ? 1 : -1);
    }).map(item => Object.assign(item.row.slice(), { __originalIndex: item.__originalIndex }));
  }

  function applySearch() {
    const query = state.query.trim().toLocaleLowerCase();
    let visible = 0;
    $$('#table-body tr').forEach(rowElement => {
      const originalIndex = Number(rowElement.dataset.originalRow);
      const row = state.rows[originalIndex] || [];
      const matches = !query || row.some(value => String(value).toLocaleLowerCase().includes(query));
      rowElement.classList.toggle('search-hidden', !matches);
      if (matches) visible++;
    });
    updateViewCount(visible);
  }
  function updateViewCount(count) {
    const shown = count ?? state.rows.filter(row => !state.query || row.some(value => String(value).toLowerCase().includes(state.query.trim().toLowerCase()))).length;
    $('#view-count').textContent = `Showing ${shown} of ${state.rows.length} rows`;
  }

  function updateCellValue(input) {
    const row = Number(input.dataset.row), column = Number(input.dataset.column);
    if (!state.rows[row]) return;
    state.rows[row][column] = input.value;
    setDirty(true);
    if (state.settings.autoHeight) fitCellTextareas(input.closest('tr'));
    updateHeadings();
    if (state.query) applySearch();
  }

  function addColumn() {
    pushHistory();
    let number = state.columns.length + 1;
    let name = `Column ${number}`;
    while (state.columns.includes(name)) name = `Column ${++number}`;
    state.columns.push(name);
    state.rows.forEach(row => row.push(''));
    state.settings.hiddenColumns = state.settings.hiddenColumns.filter(index => index < state.columns.length);
    setDirty(true); render();
    toast(`${name} added`, 'success');
  }
  function addRow(after = state.rows.length - 1) {
    pushHistory();
    const row = Array(state.columns.length).fill('');
    const position = Math.max(0, Math.min(state.rows.length, after + 1));
    state.rows.splice(position, 0, row);
    state.sort = null;
    setDirty(true); render();
    const first = $(`#table-body textarea[data-row="${position}"][data-column="0"]`);
    first?.focus();
    toast('New row added', 'success');
  }
  function deleteRow(index) {
    if (index < 0 || index >= state.rows.length) return;
    pushHistory(); state.rows.splice(index, 1); state.sort = null;
    if (state.selected?.row === index) state.selected = null;
    else if (state.selected?.row > index) state.selected.row--;
    setDirty(true); render(); toast('Row deleted');
  }
  function deleteColumn(index) {
    if (state.columns.length <= 1) { toast('A sheet needs at least one column', 'error'); return; }
    const name = state.columns[index];
    pushHistory(); state.columns.splice(index, 1); state.rows.forEach(row => row.splice(index, 1));
    state.settings.hiddenColumns = state.settings.hiddenColumns.filter(hidden => hidden !== index).map(hidden => hidden > index ? hidden - 1 : hidden);
    if (state.selected?.column === index) state.selected = null;
    else if (state.selected?.column > index) state.selected.column--;
    setDirty(true); render(); toast(`${name || 'Column'} deleted`);
  }
  function moveColumn(from, to) {
    if (to < 0 || to >= state.columns.length || from === to) return;
    pushHistory();
    const hidden = new Set(state.settings.hiddenColumns);
    const hiddenItem = hidden.has(from);
    if (from < to) state.settings.hiddenColumns = state.settings.hiddenColumns.map(index => index === from ? to : index > from && index <= to ? index - 1 : index);
    else state.settings.hiddenColumns = state.settings.hiddenColumns.map(index => index === from ? to : index >= to && index < from ? index + 1 : index);
    if (state.selected?.column === from) state.selected.column = to;
    else if (from < to && state.selected?.column > from && state.selected.column <= to) state.selected.column--;
    else if (from > to && state.selected?.column >= to && state.selected.column < from) state.selected.column++;
    const column = state.columns.splice(from, 1)[0]; state.columns.splice(to, 0, column);
    state.rows.forEach(row => { const value = row.splice(from, 1)[0]; row.splice(to, 0, value); });
    if (hiddenItem && !state.settings.hiddenColumns.includes(to)) state.settings.hiddenColumns.push(to);
    setDirty(true); render();
  }
  function beginRenameColumn(index) {
    const header = $(`#table-head th[data-column="${index}"]`);
    if (!header) return;
    const name = state.columns[index];
    const editor = document.createElement('input'); editor.className = 'header-editor'; editor.value = name;
    const target = $('.header-wrap', header); target.innerHTML = ''; target.append(editor); editor.focus(); editor.select();
    const commit = () => {
      if (!editor.isConnected) return;
      const value = editor.value.trim();
      if (value !== state.columns[index]) { pushHistory(); state.columns[index] = value; setDirty(true); }
      render();
    };
    editor.addEventListener('keydown', key => { if (key.key === 'Enter') editor.blur(); if (key.key === 'Escape') render(); });
    editor.addEventListener('blur', commit, { once: true });
  }

  function moveRow(from, to) {
    if (to < 0 || to >= state.rows.length || from === to) return;
    pushHistory();
    if (state.selected?.row === from) state.selected.row = to;
    else if (from < to && state.selected?.row > from && state.selected.row <= to) state.selected.row--;
    else if (from > to && state.selected?.row >= to && state.selected.row < from) state.selected.row++;
    const row = state.rows.splice(from, 1)[0]; state.rows.splice(to, 0, row); state.sort = null; setDirty(true); render();
  }

  function toggleColumn(index) {
    if (state.settings.hiddenColumns.includes(index)) state.settings.hiddenColumns = state.settings.hiddenColumns.filter(value => value !== index);
    else state.settings.hiddenColumns.push(index);
    onSettingsChanged(); render();
  }
  function onSettingsChanged() {
    applyTheme(); updateSettingsControls(); rememberSettings(); render();
  }
  function setTheme(theme) {
    if (!themeNames[theme]) return;
    state.settings.theme = theme;
    applyTheme(); onSettingsChanged();
  }
  function setOption(name, value) {
    state.settings[name] = value;
    onSettingsChanged();
  }

  function saveSheet(asNew = false) {
    const payload = { csv: serializeCsv(), settings: settingsForSidecar(), name: state.name };
    if (sendHost({ action: asNew || !state.path ? 'save-as' : 'save', path: state.path, ...payload })) return;
    const base = asNew || !state.path ? null : state.path;
    if (!base) {
      downloadFile(state.name || 'Untitled.csv', payload.csv, 'text/csv;charset=utf-8');
      downloadFile(`${state.name || 'Untitled.csv'}.siesvy.json`, JSON.stringify(payload.settings, null, 2), 'application/json');
      setDirty(false); toast('CSV and preferences downloaded', 'success');
    } else {
      downloadFile(state.name, payload.csv, 'text/csv;charset=utf-8');
      downloadFile(`${state.name}.siesvy.json`, JSON.stringify(payload.settings, null, 2), 'application/json');
      setDirty(false); toast('CSV and preferences downloaded', 'success');
    }
  }
  function downloadFile(name, content, type) {
    const link = document.createElement('a');
    link.href = URL.createObjectURL(new Blob([content], { type })); link.download = name;
    document.body.append(link); link.click(); link.remove(); setTimeout(() => URL.revokeObjectURL(link.href), 1000);
  }

  function startNew() {
    if (state.dirty && !window.confirm('Discard unsaved changes and start a new sheet?')) return;
    state.columns = ['Column 1']; state.rows = []; state.path = null; state.name = 'Untitled.csv'; state.sort = null; state.selected = null;
    state.settings.hiddenColumns = []; state.history = []; state.future = []; setDirty(false); render(); toast('Fresh sheet created', 'success');
  }
  function askOpen() {
    if (state.dirty && !window.confirm('Discard unsaved changes and open another CSV?')) return;
    if (sendHost({ action: 'open' })) return;
    $('#file-input').click();
  }
  function loadCsvText(text, name, path = null, settings = null) {
    const parsed = parseCsv(text);
    state.columns = parsed.columns; state.rows = parsed.rows; state.path = path; state.name = name || 'Untitled.csv'; state.sort = null; state.selected = null;
    state.history = []; state.future = [];
    if (settings) applySettings(settings);
    else {
      try { applySettings(JSON.parse(localStorage.getItem(localSettingsKey(state.name)) || '{}')); }
      catch (_) { state.settings.hiddenColumns = []; }
    }
    setDirty(false); render();
    toast(`${state.name} opened`, 'success');
  }
  function openSource() {
    state.sourceBase = serializeCsv(); $('#source-editor').value = state.sourceBase; $('#source-error').textContent = ''; $('#source-error').classList.remove('visible');
    highlightSource(state.sourceBase);
    $('#source-overlay').classList.remove('hidden'); $('#source-editor').focus();
  }
  function applySource() {
    try {
      const parsed = parseCsv($('#source-editor').value);
      pushHistory(); state.columns = parsed.columns; state.rows = parsed.rows;
      state.settings.hiddenColumns = state.settings.hiddenColumns.filter(index => index < state.columns.length);
      state.sort = null; state.selected = null; setDirty(true); render(); $('#source-overlay').classList.add('hidden'); toast('Source applied to the sheet', 'success');
    } catch (error) { $('#source-error').textContent = error.message; $('#source-error').classList.add('visible'); }
  }

  function toast(message, kind = '') {
    const item = document.createElement('div'); item.className = `toast ${kind}`; item.textContent = message; $('#toast-region').append(item);
    setTimeout(() => { item.style.opacity = '0'; item.style.transform = 'translateY(4px)'; setTimeout(() => item.remove(), 180); }, 2500);
  }
  function openPopover(id, button) {
    const popover = $(`#${id}`); const wasOpen = !popover.classList.contains('hidden');
    $$('.context-popover').forEach(item => item.classList.add('hidden'));
    if (wasOpen) return;
    popover.classList.remove('hidden');
    const rect = button.getBoundingClientRect();
    const left = Math.min(window.innerWidth - popover.offsetWidth - 12, Math.max(12, rect.right - popover.offsetWidth));
    const top = Math.min(window.innerHeight - popover.offsetHeight - 12, rect.bottom + 7);
    popover.style.left = `${left}px`; popover.style.top = `${top}px`;
  }

  $('#new-button').addEventListener('click', startNew);
  $('#open-button').addEventListener('click', askOpen);
  $('#save-button').addEventListener('click', () => saveSheet());
  $('#source-button').addEventListener('click', openSource);
  $('#apply-source').addEventListener('click', applySource);
  $('#source-editor').addEventListener('input', event => { highlightSource(event.target.value); $('#source-error').classList.remove('visible'); });
  $('#source-editor').addEventListener('scroll', event => {
    const highlight = $('#source-highlight');
    highlight.scrollTop = event.target.scrollTop; highlight.scrollLeft = event.target.scrollLeft;
  });
  $('#add-row-button').addEventListener('click', () => addRow());
  $('#footer-add-row').addEventListener('click', () => addRow());
  $('#add-column-button').addEventListener('click', addColumn);
  $('#empty-add-column').addEventListener('click', addColumn);
  $('#wrap-menu').addEventListener('change', event => setOption('wrapText', event.target.checked));
  $('#theme-picker').addEventListener('click', event => { const choice = event.target.closest('[data-theme-choice]'); if (choice) setTheme(choice.dataset.themeChoice); });
  $('#settings-button').addEventListener('click', () => $('#settings-overlay').classList.remove('hidden'));
  $('#more-button').addEventListener('click', event => openPopover('more-popover', event.currentTarget));
  $('#view-options-button').addEventListener('click', event => openPopover('view-popover', event.currentTarget));
  $('#columns-button').addEventListener('click', event => {
    const button = event.currentTarget, popover = $('#columns-popover');
    popover.innerHTML = `<div class="popover-title">Visible columns</div>${state.columns.map((name, index) => `<button class="popover-option ${state.settings.hiddenColumns.includes(index) ? '' : 'checked'}" data-toggle-column="${index}"><span style="color:${columnColor(index)}">●</span>&nbsp; ${escapeHtml(name || `Column ${index + 1}`)} <span class="check-mark"></span></button>`).join('') || '<div class="popover-title">No columns yet</div>'}`;
    openPopover('columns-popover', button);
  });
  $('#columns-popover').addEventListener('click', event => { const item = event.target.closest('[data-toggle-column]'); if (item) { toggleColumn(Number(item.dataset.toggleColumn)); $('#columns-button').click(); } });
  $('#auto-width-toggle').addEventListener('change', event => setOption('autoWidth', event.target.checked));
  $('#auto-height-toggle').addEventListener('change', event => setOption('autoHeight', event.target.checked));
  $('#row-numbers-toggle').addEventListener('change', event => setOption('showRowNumbers', event.target.checked));
  $('#row-height-range').addEventListener('input', event => {
    state.settings.rowHeight = Number(event.target.value);
    document.documentElement.style.setProperty('--row-height', `${state.settings.rowHeight}px`);
    $('#row-height-value').textContent = `${state.settings.rowHeight} px`;
    rememberSettings();
  });
  $('#auto-width-menu').addEventListener('change', event => setOption('autoWidth', event.target.checked));
  $('#auto-height-menu').addEventListener('change', event => setOption('autoHeight', event.target.checked));
  $('#row-numbers-menu').addEventListener('change', event => setOption('showRowNumbers', event.target.checked));
  $('#search-input').addEventListener('input', event => { state.query = event.target.value; applySearch(); });
  $('#shortcuts-button').addEventListener('click', () => $('#shortcuts-overlay').classList.remove('hidden'));
  $('#save-as-option').addEventListener('click', () => { $('#more-popover').classList.add('hidden'); saveSheet(true); });
  $('#download-template').addEventListener('click', () => downloadFile('blank.csv', 'Column 1\r\n', 'text/csv;charset=utf-8'));
  $('#association-option').addEventListener('click', () => {
    if (sendHost({ action: 'register-association' })) toast('Adding Siesvy to your CSV open-with choices…');
    else toast('Run Siesvy with --register-csv to add it to your system’s CSV open-with choices.');
    $('#more-popover').classList.add('hidden');
  });
  $('#about-option').addEventListener('click', () => { toast('Siesvy CSV Studio · version 1.0'); $('#more-popover').classList.add('hidden'); });

  document.addEventListener('click', event => {
    const close = event.target.closest('[data-close]');
    if (close) $(`#${close.dataset.close}`).classList.add('hidden');
    if (event.target.classList.contains('overlay')) event.target.classList.add('hidden');
    if (!event.target.closest('.context-popover') && !event.target.closest('#more-button') && !event.target.closest('#view-options-button') && !event.target.closest('#columns-button'))
      $$('.context-popover').forEach(item => item.classList.add('hidden'));
  });

  $('#table-head').addEventListener('click', event => {
    if (event.target.id === 'head-add-column') { addColumn(); return; }
    const move = event.target.closest('[data-move-column]');
    if (move) { moveColumn(Number(move.dataset.moveColumn), Number(move.dataset.moveColumn) + Number(move.dataset.direction)); return; }
    const remove = event.target.closest('[data-delete-column]');
    if (remove) { deleteColumn(Number(remove.dataset.deleteColumn)); return; }
    const header = event.target.closest('th[data-column]');
    if (!header || event.target.closest('.header-menu') || event.target.closest('.header-editor')) return;
    const index = Number(header.dataset.column);
    const direction = state.sort?.column === index && state.sort.direction === 'asc' ? 'desc' : 'asc';
    state.sort = { column: index, direction }; render();
  });
  $('#table-head').addEventListener('dblclick', event => {
    const header = event.target.closest('th[data-column]');
    if (!header || event.target.closest('.header-menu') || event.target.closest('.header-editor')) return;
    beginRenameColumn(Number(header.dataset.column));
  });
  $('#table-head').addEventListener('contextmenu', event => {
    const header = event.target.closest('th[data-column]');
    if (!header) return;
    event.preventDefault();
    const index = Number(header.dataset.column), popover = $('#column-context-popover');
    popover.dataset.column = index;
    popover.innerHTML = `<button class="popover-option" data-column-context-action="rename">Rename column</button><button class="popover-option" data-column-context-action="left" ${index === 0 ? 'disabled' : ''}>Move left</button><button class="popover-option" data-column-context-action="right" ${index === state.columns.length - 1 ? 'disabled' : ''}>Move right</button><button class="popover-option column-delete-option" data-column-context-action="delete" ${state.columns.length <= 1 ? 'disabled' : ''}>Delete column</button>`;
    popover.classList.remove('hidden');
    popover.style.left = `${Math.min(window.innerWidth - popover.offsetWidth - 12, Math.max(12, event.clientX))}px`;
    popover.style.top = `${Math.min(window.innerHeight - popover.offsetHeight - 12, Math.max(12, event.clientY))}px`;
  });
  $('#column-context-popover').addEventListener('click', event => {
    const action = event.target.closest('[data-column-context-action]');
    if (!action || action.disabled) return;
    const index = Number($('#column-context-popover').dataset.column);
    $('#column-context-popover').classList.add('hidden');
    if (action.dataset.columnContextAction === 'rename') beginRenameColumn(index);
    else if (action.dataset.columnContextAction === 'left') moveColumn(index, index - 1);
    else if (action.dataset.columnContextAction === 'right') moveColumn(index, index + 1);
    else if (action.dataset.columnContextAction === 'delete') deleteColumn(index);
  });

  $('#table-body').addEventListener('focusin', event => {
    const input = event.target.closest('.cell-input'); if (!input) return;
    $$('.selected-cell').forEach(cell => cell.classList.remove('selected-cell'));
    input.closest('td').classList.add('selected-cell');
    state.selected = { row: Number(input.dataset.row), column: Number(input.dataset.column) };
    state.editBase = { snapshot: snapshot(), value: input.value, row: state.selected.row, column: state.selected.column };
    $('#selection-status').textContent = `${state.columns[state.selected.column] || `Column ${state.selected.column + 1}`} · row ${state.selected.row + 1}`;
  });
  $('#table-body').addEventListener('input', event => { const input = event.target.closest('.cell-input'); if (input) updateCellValue(input); });
  $('#table-body').addEventListener('focusout', event => {
    const input = event.target.closest('.cell-input'); if (!input || !state.editBase) return;
    const base = state.editBase; state.editBase = null;
    if (base.value !== input.value) { state.history.push(base.snapshot); if (state.history.length > 120) state.history.shift(); state.future.length = 0; updateUndoButtons(); }
  });
  $('#table-body').addEventListener('contextmenu', event => {
    const row = event.target.closest('tr[data-original-row]'); if (!row) return;
    event.preventDefault();
    const popover = $('#row-popover'), index = Number(row.dataset.originalRow);
    popover.dataset.row = index;
    $$('#row-popover [data-row-action]').forEach(button => { button.dataset.row = index; });
    popover.classList.remove('hidden');
    popover.style.left = `${Math.min(window.innerWidth - popover.offsetWidth - 12, event.clientX)}px`;
    popover.style.top = `${Math.min(window.innerHeight - popover.offsetHeight - 12, event.clientY)}px`;
  });
  $('#row-popover').addEventListener('click', event => {
    const action = event.target.closest('[data-row-action]'); if (!action) return;
    const index = Number(action.dataset.row), kind = action.dataset.rowAction;
    if (kind === 'delete') deleteRow(index);
    else if (kind === 'up') moveRow(index, index - 1);
    else if (kind === 'down') moveRow(index, index + 1);
    $('#row-popover').classList.add('hidden');
  });
  $('#table-body').addEventListener('paste', event => {
    const input = event.target.closest('.cell-input'); if (!input) return;
    const text = event.clipboardData?.getData('text'); if (!text || (!text.includes('\t') && !text.includes('\n'))) return;
    event.preventDefault();
    const rows = text.replace(/\r\n/g, '\n').replace(/\r/g, '\n').replace(/\n$/, '').split('\n').map(row => row.split('\t'));
    const startRow = Number(input.dataset.row), startCol = Number(input.dataset.column); pushHistory();
    const targetWidth = startCol + Math.max(...rows.map(row => row.length));
    while (state.columns.length < targetWidth) { state.columns.push(`Column ${state.columns.length + 1}`); state.rows.forEach(row => row.push('')); }
    while (state.rows.length < startRow + rows.length) state.rows.push(Array(state.columns.length).fill(''));
    rows.forEach((row, rowIndex) => row.forEach((value, columnIndex) => { state.rows[startRow + rowIndex][startCol + columnIndex] = value; }));
    setDirty(true); render(); $(`#table-body input[data-row="${startRow}"][data-column="${startCol}"]`)?.focus(); toast(`${rows.length} row${rows.length === 1 ? '' : 's'} pasted`, 'success');
  });

  $('#file-input').addEventListener('change', async event => {
    const file = event.target.files?.[0]; if (!file) return;
    try { loadCsvText(await file.text(), file.name, null); }
    catch (error) { toast(error.message, 'error'); }
    event.target.value = '';
  });
  document.addEventListener('dragover', event => { event.preventDefault(); document.body.classList.add('dragging-file'); });
  document.addEventListener('dragleave', event => { if (!event.relatedTarget) document.body.classList.remove('dragging-file'); });
  document.addEventListener('drop', async event => {
    event.preventDefault(); document.body.classList.remove('dragging-file');
    const file = [...(event.dataTransfer?.files || [])].find(item => item.name.toLowerCase().endsWith('.csv'));
    if (file && (!state.dirty || window.confirm('Discard unsaved changes and open the dropped CSV?'))) loadCsvText(await file.text(), file.name, null);
  });

  document.addEventListener('keydown', event => {
    const command = event.metaKey || event.ctrlKey;
    if (event.key === 'Escape') { $$('.overlay').forEach(overlay => overlay.classList.add('hidden')); $$('.context-popover').forEach(popover => popover.classList.add('hidden')); }
    if (!command || document.activeElement === $('#source-editor')) return;
    const key = event.key.toLowerCase();
    if (key === 'z' && !event.shiftKey) { event.preventDefault(); undo(); }
    else if (key === 'y' || (key === 'z' && event.shiftKey)) { event.preventDefault(); redo(); }
    else if (key === 's') { event.preventDefault(); saveSheet(); }
    else if (key === 'o') { event.preventDefault(); askOpen(); }
    else if (key === 'n') { event.preventDefault(); startNew(); }
    else if (key === 'f') { event.preventDefault(); $('#search-input').focus(); $('#search-input').select(); }
    else if (key === 'enter' && state.selected) { event.preventDefault(); addRow(state.selected.row); }
  });

  function handleHostMessage(raw) {
    try {
      const message = typeof raw === 'string' ? JSON.parse(raw) : raw;
      if (message.type === 'host-ready') {
        if (message.path) sendHost({ action: 'load-path', path: message.path });
      } else if (message.type === 'loaded') {
        loadCsvText(message.csv, message.path.split(/[\\/]/).pop(), message.path, message.settings);
      } else if (message.type === 'saved') {
        state.path = message.path; state.name = message.path.split(/[\\/]/).pop(); setDirty(false); updateHeadings();
        $('#sync-label').textContent = 'Saved to file'; toast(`Saved ${state.name}`, 'success');
      } else if (message.type === 'host-error') toast(message.message || 'The file operation failed.', 'error');
      else if (message.type === 'settings-saved') $('#settings-saved').textContent = 'Saved with this file';
      else if (message.type === 'association-result') toast(message.success ? 'Siesvy is ready to open CSV files.' : 'Could not update the CSV open-with choice.', message.success ? 'success' : 'error');
    } catch (error) { toast(`Could not read the host response: ${error.message}`, 'error'); }
  }
  if (window.external && typeof window.external.receiveMessage === 'function') window.external.receiveMessage(handleHostMessage);
  window.addEventListener('beforeunload', event => {
    if (state.dirty) { event.preventDefault(); event.returnValue = ''; }
  });

  try {
    const saved = JSON.parse(localStorage.getItem(localSettingsKey()) || '{}');
    applySettings(saved);
  } catch (_) { /* start from the default theme */ }
  loadCsvText(starterCsv, 'quarterly-orders.csv', null);
  setDirty(false);
  updateUndoButtons();
  sendHost({ action: 'ready' });
})();
