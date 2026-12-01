// Minimal mock of the Apps Script services, to run doPost end-to-end and catch runtime errors.
const fs = require('fs'); const vm = require('vm'); const path = require('path');
const src = fs.readFileSync(path.join(__dirname, '../GoogleSheet/SwimRaceAnalysis.gs'), 'utf8');
// (2.22.0) The other file of the same Apps Script project (the report of the 2nd version): the files of a project share their names.
const v2Path = path.join(__dirname, '../GoogleSheet/SwimReportV2.gs');
const srcV2 = fs.existsSync(v2Path) ? fs.readFileSync(v2Path, 'utf8') : '';

// Τι σχεδιάζει το Google από ένα γράφημα του φύλλου (στο PDF και στην εικόνα του, getAs): μόνο τον τίτλο με την περιοχή του
// γραφήματος σε % (ως την 2.2.1) ή με τιμές πάνω στις σειρές (dataLabel: στα PDF 2.5–2.9.4 σωζόταν μόνο η πίτα, χωρίς τιμές).
function titleOnly(opts) {
  const area = opts && opts.chartArea;
  if (area && (/%/.test(String(area.width)) || /%/.test(String(area.height)))) return true;
  const s = (opts && opts.series) || {};
  return Object.keys(s).some(k => s[k] && s[k].dataLabel);
}

// Ένα γράφημα όπως τυπώνεται: οι περιοχές του με τις τιμές τους (από το φύλλο τη στιγμή της εξαγωγής) και πόσες από τις
// γραμμές / στήλες τους είναι κρυμμένες.
function chartInfo(sheet, ch) {
  const ranges = (ch.ranges || []).map(rg => {
    let hidden = 0;
    for (let i = 0; i < rg._nr; i++) if (sheet._hiddenRows[rg._r + i]) hidden++;
    for (let j = 0; j < rg._nc; j++) if (sheet._hiddenCols[rg._c + j]) hidden++;
    return { r: rg._r, c: rg._c, nr: rg._nr, nc: rg._nc, values: sheet.getRange(rg._r, rg._c, rg._nr, rg._nc).getValues(), hidden };
  });
  return { type: ch.type, title: (ch.opts || {}).title, hidden: ch.hidden || null, titleOnly: titleOnly(ch.opts), ranges };
}

function makeSheet(ss, name, id, opts) {
  opts = opts || {};
  const cells = {}; const merges = []; const charts = []; const images = [];
  const rowHeights = {}; const colWidths = {}; const forced = {};
  let maxRows = 1000, maxCols = 26;
  const sheet = {
    _cells: cells, _charts: charts, _images: images, _name: name, _rowHeights: rowHeights, _colWidths: colWidths, _forced: forced, _merges: merges,
    getName: () => sheet._name, setName: n => { sheet._name = n; },
    getSheetId: () => id, getParent: () => ss,
    getMaxRows: () => maxRows, getMaxColumns: () => maxCols,
    insertRowsAfter: (a, n) => { maxRows += n; }, insertColumnsAfter: (a, n) => { maxCols += n; },
    // Γραμμές πριν από μια γραμμή: τα κελιά, τα ύψη, οι ενώσεις, τα γραφήματα και (εκτός αν opts.imagesStay) οι εικόνες κατεβαίνουν.
    insertRowsBefore: (row, n) => {
      if (!(n > 0)) throw new Error('insertRowsBefore: bad count');
      const moved = {};
      for (const k in cells) { const [r, c] = k.split(':').map(Number); moved[(r >= row ? r + n : r) + ':' + c] = cells[k]; }
      for (const k in cells) delete cells[k];
      Object.assign(cells, moved);
      const shift = o => { const out = {}; Object.keys(o).forEach(k => { const r = +k; out[r >= row ? r + n : r] = o[k]; }); return out; };
      const rh = shift(rowHeights), fo = shift(forced);
      Object.keys(rowHeights).forEach(k => delete rowHeights[k]); Object.assign(rowHeights, rh);
      Object.keys(forced).forEach(k => delete forced[k]); Object.assign(forced, fo);
      merges.forEach(m => { if (m[0] >= row) m[0] += n; });
      // Τα γραφήματα κατεβαίνουν, και οι περιοχές των δεδομένων τους μαζί με τις γραμμές τους.
      charts.forEach(ch => {
        if (ch.pos && ch.pos[0] >= row) ch.pos[0] += n;
        (ch.ranges || []).forEach(rg => { if (rg._r >= row) rg._r += n; });
      });
      if (!opts.imagesStay) images.forEach(im => { if (im.row >= row) im.row += n; });
      maxRows += n;
    },
    deleteRows: (row, n) => {
      const moved = {};
      for (const k in cells) {
        const [r, c] = k.split(':').map(Number);
        if (r < row) moved[k] = cells[k];
        else if (r >= row + n) moved[(r - n) + ':' + c] = cells[k];
      }
      for (const k in cells) delete cells[k];
      Object.assign(cells, moved);
      maxRows -= n;
    },
    getLastRow: () => { let m = 0; for (const k in cells) { const r = +k.split(':')[0]; if (cells[k].v !== '' && cells[k].v !== null && r > m) m = r; } return m; },
    getLastColumn: () => { let m = 0; for (const k in cells) { const c = +k.split(':')[1]; if (cells[k].v !== '' && cells[k].v !== null && c > m) m = c; } return m; },
    clear: () => { for (const k in cells) delete cells[k]; },
    appendRow: values => { const r = sheet.getLastRow() + 1; sheet.getRange(r, 1, 1, values.length).setValues([values]); return sheet; },
    getCharts: () => charts.slice(), removeChart: c => charts.splice(charts.indexOf(c), 1),
    insertChart: c => charts.push(c),
    newChart: () => {
      const b = { ranges: [], opts: {}, type: null, transpose: false, pos: null };
      const api = {
        asLineChart: () => { b.type = 'line'; return api; }, asColumnChart: () => { b.type = 'column'; return api; },
        asPieChart: () => { b.type = 'pie'; return api; }, asComboChart: () => { b.type = 'combo'; return api; },
        setChartType: t => { b.type = t; return api; }, setTransposeRowsAndColumns: v => { b.transpose = v; return api; },
        // Τα δεδομένα κρυμμένων γραμμών / στηλών (Charts.ChartHiddenDimensionStrategy).
        setHiddenDimensionStrategy: s => { if (!s) throw new Error('hidden dimension strategy'); b.hidden = s; return api; },
        addRange: r => { if (!r || !r._nr) throw new Error('bad chart range'); b.ranges.push(r); return api; },
        setOption: (k, v) => { if (v === undefined) throw new Error('undefined chart option ' + k); b.opts[k] = v; return api; },
        setPosition: (r, c, ox, oy) => { b.pos = [r, c, ox || 0, oy || 0]; return api; },
        build: () => {
          b.getRanges = () => b.ranges;
          b._id = b._id || ++sheet._chartSeq;
          b.getChartId = () => b._id;
          b.getContainerInfo = () => ({ getAnchorRow: () => b.pos[0], getAnchorColumn: () => b.pos[1], getOffsetX: () => b.pos[2], getOffsetY: () => b.pos[3] });
          b.getOptions = () => ({ get: k => b.opts[k] });
          // Η εικόνα του γραφήματος (όπως το σχεδιάζει το Google): ένα PNG με το μέγεθός του, από το γράφημα (_chart). Όπως στο
          // PDF, μόνο ο τίτλος (λίγα bytes) με περιοχή σε % ή με τιμές πάνω στις σειρές (titleOnly).
          b.getAs = type => {
            sheet._chartImages = (sheet._chartImages || 0) + 1;
            const blob = makeBlob(titleOnly(b.opts) ? [137, 80, 78, 71] : [137, 80, 78, 71].concat(new Array(60).fill(7)), type, 'chart.png');
            blob._size = [b.opts.width || 546, b.opts.height || 300];
            blob._chart = b;
            return blob;
          };
          // modify(): ο builder του ίδιου γραφήματος (για updateChart).
          b.modify = () => {
            const m = { setPosition: (r, c, ox, oy) => { m._pos = [r, c, ox || 0, oy || 0]; return m; }, build: () => ({ _of: b, _pos: m._pos || b.pos }) };
            return m;
          };
          return b;
        },
      };
      return api;
    },
    _chartSeq: 0,
    updateChart: c => { if (!c || !c._of || charts.indexOf(c._of) < 0) throw new Error('updateChart: not a chart of the sheet'); c._of.pos = c._pos; sheet._chartMoves = (sheet._chartMoves || 0) + 1; },
    getImages: () => images.slice(),
    insertImage: (blob, col, row, ox, oy) => {
      if (!blob || !blob._bytes) throw new Error('insertImage needs a blob');
      const im = { blob, col, row, ox: ox || 0, oy: oy || 0, w: null, h: null };
      im.setWidth = w => { im.w = w; return im; }; im.setHeight = h => { im.h = h; return im; };
      // Φυσικό μέγεθος: blob._size [w, h] (αλλιώς 1280 x 720).
      im.getInherentWidth = () => (blob._size || [1280, 720])[0]; im.getInherentHeight = () => (blob._size || [1280, 720])[1];
      im.setAnchorCell = rng => { im.col = rng.getColumn(); im.row = rng.getRow(); return im; };
      im.setAnchorCellXOffset = x => { im.ox = x; return im; };
      im.setAnchorCellYOffset = y => { im.oy = y; return im; };
      im.getAnchorCell = () => sheet.getRange(im.row, im.col);
      im.setAltTextTitle = t => { im.alt = String(t); return im; }; im.getAltTextTitle = () => im.alt || '';
      im.remove = () => { const i = images.indexOf(im); if (i < 0) throw new Error('image already removed'); images.splice(i, 1); };
      sheet._inserted = (sheet._inserted || 0) + 1;
      images.push(im);
      return im;
    },
    getRangeList: list => {
      if (!Array.isArray(list) || !list.length) throw new Error('bad rangelist');
      return {
        setNumberFormat: f => { if (typeof f !== 'string') throw new Error('fmt'); },
        // (2.16.6) Τα πλαίσια όλα μαζί: κάθε περιοχή A1:B2 μετρά ως πλαίσιο.
        setBorder: () => {
          list.forEach(a1 => { if (!/^[A-Z]+\d+:[A-Z]+\d+$/.test(a1)) throw new Error('bad box ' + a1); });
          sheet._boxes = (sheet._boxes || 0) + list.length;
        }
      };
    },
    setRowHeight: (r, h) => { rowHeights[r] = h; },
    setRowHeights: (r, n, h) => { for (let i = 0; i < n; i++) rowHeights[r + i] = h; },
    setRowHeightsForced: (r, n, h) => { if (!(h > 0) || !(n > 0)) throw new Error('bad row heights'); for (let i = 0; i < n; i++) { rowHeights[r + i] = h; forced[r + i] = true; } },
    setColumnWidth: (c, w) => { colWidths[c] = w; },
    setHiddenGridlines: () => {}, setFrozenRows: () => {},
    // Κρυμμένες γραμμές και στήλες.
    _hiddenRows: {}, _hiddenCols: {},
    hideRows: (r, n) => { for (let i = 0; i < (n || 1); i++) sheet._hiddenRows[r + i] = true; },
    showRows: (r, n) => { for (let i = 0; i < (n || 1); i++) delete sheet._hiddenRows[r + i]; },
    hideColumns: (c, n) => { for (let i = 0; i < (n || 1); i++) sheet._hiddenCols[c + i] = true; },
    showColumns: (c, n) => { for (let i = 0; i < (n || 1); i++) delete sheet._hiddenCols[c + i]; },
    isRowHiddenByUser: r => !!sheet._hiddenRows[r], isColumnHiddenByUser: c => !!sheet._hiddenCols[c],
    setFrozenColumns: () => {},
    _rules: [], _validations: {}, _activeRanges: [], _notes: {},
    setConditionalFormatRules: rules => { if (!Array.isArray(rules) || rules.some(x => !x || !x._built)) throw new Error('bad rules'); sheet._rules = rules; },
    getConditionalFormatRules: () => sheet._rules.slice(),
    // selection: [[row, numRows], ...]
    _select: list => { sheet._activeRanges = list; ss.setActiveSheet(sheet); },
    getActiveRangeList: () => ({ getRanges: () => sheet._activeRanges.map(([r, n]) => sheet.getRange(r, 1, n, 1)) }),
    getActiveRange: () => { const a = sheet._activeRanges[0] || [1, 1]; return sheet.getRange(a[0], 1, a[1], 1); },
    getRange: function (a, b, c, d) {
      let r, col, nr = 1, nc = 1;
      if (typeof a === 'string') {
        const m = a.match(/^([A-Z]+)(\d+)(?::([A-Z]+)(\d+))?$/);
        const L = s => s.split('').reduce((x, ch) => x * 26 + ch.charCodeAt(0) - 64, 0);
        r = +m[2]; col = L(m[1]); if (m[3]) { nr = +m[4] - r + 1; nc = L(m[3]) - col + 1; }
      } else { r = a; col = b; nr = c || 1; nc = d || 1; }
      const rng = {
        _r: r, _c: col, _nr: nr, _nc: nc,
        // Ένας τύπος δίνει 0, ή ό,τι δίνει το opts.formulaValue(φύλλο, γραμμή, στήλη, τύπος) (π.χ. "" για ένα κελί χωρίς τιμή).
        getValues: () => Array.from({ length: nr }, (_, i) => Array.from({ length: nc }, (_, j) => {
          const x = cells[(r + i) + ':' + (col + j)];
          if (!x) return '';
          return String(x.v).startsWith('=') ? (opts.formulaValue ? opts.formulaValue(sheet, r + i, col + j, x.v) : 0) : x.v;
        })),
        getDisplayValues: () => Array.from({ length: nr }, (_, i) => Array.from({ length: nc }, (_, j) => { const x = cells[(r + i) + ':' + (col + j)]; return x ? String(x.v) : ''; })),
        getFormulas: () => Array.from({ length: nr }, (_, i) => Array.from({ length: nc }, (_, j) => { const x = cells[(r + i) + ':' + (col + j)]; return x && String(x.v).startsWith('=') ? x.v : ''; })),
        getValue: () => { const x = cells[r + ':' + col]; return x ? x.v : ''; },
        // Τύποι R1C1 (κρατιούνται ως έχουν, με το πρόθεμα R1C1:) και μορφή αριθμών ανά κελί.
        getFormulasR1C1: () => Array.from({ length: nr }, (_, i) => Array.from({ length: nc }, (_, j) => { const x = cells[(r + i) + ':' + (col + j)]; return x && String(x.v).startsWith('=') ? String(x.v) : ''; })),
        setFormulaR1C1: f => { cells[r + ':' + col] = { v: f }; return rng; },
        getNumberFormat: () => { const x = cells[r + ':' + col]; return x && x.fmt ? x.fmt : 'General'; },
        getRow: () => r, getColumn: () => col, getNumRows: () => nr, getNumColumns: () => nc,
        clearContent: () => { for (let i = 0; i < nr; i++) for (let j = 0; j < nc; j++) delete cells[(r + i) + ':' + (col + j)]; return rng; },
        setDataValidation: v => { if (!v || !v._built) throw new Error('bad validation'); for (let i = 0; i < nr; i++) for (let j = 0; j < nc; j++) sheet._validations[(r + i) + ':' + (col + j)] = v; return rng; },
        clearDataValidations: () => { for (let i = 0; i < nr; i++) for (let j = 0; j < nc; j++) delete sheet._validations[(r + i) + ':' + (col + j)]; return rng; },
        setWrap: () => rng,
        // Όπως το Sheets: ένα κελί κρατά ως 50.000 χαρακτήρες (πάνω από αυτό η εγγραφή όλης της περιοχής αποτυγχάνει).
        setValues: vals => { if (vals.length !== nr || vals[0].length !== nc) throw new Error(`setValues size ${vals.length}x${vals[0].length} != ${nr}x${nc}`); vals.forEach(row => row.forEach(cellLimit)); vals.forEach((row, i) => row.forEach((v, j) => { cells[(r + i) + ':' + (col + j)] = { v }; })); return rng; },
        // Η τιμή αλλάζει, η μορφή του κελιού μένει (όπως στο Sheets).
        setValue: v => { cellLimit(v); const k = r + ':' + col; cells[k] = cells[k] && cells[k].fmt ? { v, fmt: cells[k].fmt } : { v }; return rng; },
        merge: () => { merges.push([r, col, nr, nc]); return rng; }, breakApart: () => rng,
      };
      ['setNumberFormats','setBackgrounds','setFontWeights','setFontStyles','setFontColors','setFontSizes','setHorizontalAlignments','setWraps','setVerticalAlignments'].forEach(fn => {
        rng[fn] = arr => { if (arr.length !== nr || arr[0].length !== nc) throw new Error(fn + ' size mismatch'); return rng; };
      });
      ['setVerticalAlignment','setFontFamily','setBorder','setFontWeight','setBackground'].forEach(fn => { rng[fn] = () => rng; });
      // Οι σημειώσεις των κελιών (κενή = καμία).
      rng.setNote = t => { if (typeof t !== 'string') throw new Error('setNote: text'); for (let i = 0; i < nr; i++) for (let j = 0; j < nc; j++) { if (t) sheet._notes[(r + i) + ':' + (col + j)] = t; else delete sheet._notes[(r + i) + ':' + (col + j)]; } return rng; };
      rng.clearNote = () => rng.setNote('');
      rng.getNote = () => sheet._notes[r + ':' + col] || '';
      rng.setNumberFormat = f => { if (nr === 1 && nc === 1) { const k = r + ':' + col; cells[k] = Object.assign(cells[k] || { v: '' }, { fmt: f }); } return rng; };
      return rng;
    },
  };
  return sheet;
}

// Όπως το Sheets: «Your input contains more than the maximum of 50000 characters in a single cell.»
function cellLimit(v) {
  if (typeof v === 'string' && v.length > 50000) throw new Error('Your input contains more than the maximum of 50000 characters in a single cell.');
}
function makeBlob(bytes, type, name) {
  // Όπως το Apps Script: ένα κείμενο γίνεται τα bytes του σε UTF-8.
  if (typeof bytes === 'string') bytes = Array.from(Buffer.from(bytes, 'utf8'));
  const blob = { _bytes: bytes || [], _type: type || 'application/octet-stream', _name: name || '' };
  blob.setName = n => { blob._name = n; return blob; };
  blob.getBytes = () => blob._bytes; blob.getContentType = () => blob._type; blob.getName = () => blob._name;
  blob.copyBlob = () => makeBlob(blob._bytes.slice(), blob._type, blob._name);
  blob.getDataAsString = cs => Buffer.from(blob._bytes).toString(cs && /8859|latin/i.test(cs) ? 'latin1' : 'utf8');
  return blob;
}
const iter = arr => { let i = 0; return { hasNext: () => i < arr.length, next: () => arr[i++] }; };
// Drive: φάκελοι με αρχεία (id 33 χαρακτήρων όπως στο Drive), ώστε να ελέγχονται τα στιγμιότυπα και τα elite καρέ.
function makeDrive() {
  const files = {}; let seq = 0;
  const newId = p => (p + String(++seq)).padEnd(33, 'x');
  function makeFolder(name, parent) {
    const id = newId('folder');
    const folder = { _name: name, _files: [], _folders: [], getId: () => id, getName: () => name, getUrl: () => 'https://drive/folders/' + id,
      getFoldersByName: n => iter(folder._folders.filter(f => f._name === n)),
      createFolder: n => { const f = makeFolder(n, folder); folder._folders.push(f); return f; },
      getFilesByName: n => iter(folder._files.filter(f => f.getName() === n && !f._trashed)),
      createFile: blob => {
        const fid = newId('file');
        const f = { _blob: blob, _trashed: false, getId: () => fid, getName: () => blob._name || 'file', getUrl: () => 'https://drive.google.com/file/d/' + fid + '/view',
          getBlob: () => blob, setTrashed: v => { f._trashed = v; }, getParents: () => iter([folder]), moveTo: () => {} };
        folder._files.push(f); files[fid] = f; return f;
      } };
    return folder;
  }
  const root = makeFolder('root', null);
  // Τα Google Sheet ως αρχεία του Drive (2.16.2): με το id τους, όνομα, κάδο, τύπο και ημερομηνίες (φτιάχτηκε ανά λεπτό, με τη σειρά).
  let sheetSeq = 0;
  const addSpreadsheet = ss => {
    const f = { _ss: ss, _trashed: false, _created: Date.UTC(2026, 9, 1) + (++sheetSeq) * 60000,
      getId: () => ss.getId(), getName: () => ss.getName(), setName: n => { ss.rename(n); return f; }, getUrl: () => ss.getUrl(),
      isTrashed: () => f._trashed, setTrashed: v => { f._trashed = v; return f; },
      getMimeType: () => 'application/vnd.google-apps.spreadsheet',
      getDateCreated: () => new Date(f._created), getLastUpdated: () => new Date(f._created),
      getParents: () => iter([root]), moveTo: () => f };
    files[ss.getId()] = f;
    return f;
  };
  const drive = {
    _files: files, _root: root, _addSpreadsheet: addSpreadsheet,
    getFileById: id => { if (files[id]) return files[id]; return { moveTo: () => {}, getId: () => id, getParents: () => iter([]), getBlob: () => makeBlob([1, 2, 3], 'image/jpeg', 'x'), getName: () => 'x' }; },
    getFoldersByName: n => iter(allFolders().filter(f => f._name === n)),
    createFolder: n => root.createFolder(n),
    // Όλο το Drive: αρχεία με αυτό το όνομα (σε όποιον φάκελο), φάκελος με το id του.
    getFilesByName: n => iter(Object.keys(files).map(k => files[k]).filter(f => f.getName() === n && !f._trashed)),
    getFolderById: id => { const f = allFolders().find(x => x.getId() === id); if (!f) throw new Error('no folder ' + id); return f; },
  };
  function allFolders() { const out = []; const walk = f => { f._folders.forEach(x => { out.push(x); walk(x); }); }; walk(root); return out; }
  return drive;
}

let nextId = 100;
// Αντίγραφο ενός φύλλου (copyTo): κελιά, ύψη, πλάτη, ενώσεις, γραφήματα και εικόνες· όνομα "Copy of …".
function copySheet(src, dest, opts) {
  let name = 'Copy of ' + src.getName();
  while (dest.getSheetByName(name)) name += ' (2)';
  const copy = dest.insertSheet(name);
  Object.keys(src._cells).forEach(k => { copy._cells[k] = Object.assign({}, src._cells[k]); });
  Object.assign(copy._rowHeights, src._rowHeights); Object.assign(copy._colWidths, src._colWidths); Object.assign(copy._forced, src._forced);
  src._merges.forEach(m => copy._merges.push(m.slice()));
  src._charts.forEach(ch => {
    const b = copy.newChart();
    ch.ranges.forEach(r => b.addRange(copy.getRange(r._r, r._c, r._nr, r._nc)));
    Object.keys(ch.opts).forEach(k => b.setOption(k, ch.opts[k]));
    if (ch.hidden) b.setHiddenDimensionStrategy(ch.hidden);
    b.setPosition(ch.pos[0], ch.pos[1], ch.pos[2], ch.pos[3]);
    const built = b.build();
    built.type = ch.type;
    copy.insertChart(built);
  });
  Object.assign(copy._hiddenRows, src._hiddenRows); Object.assign(copy._hiddenCols, src._hiddenCols);
  // opts.copyImages === false: ένα copyTo που δεν αντιγράφει τις εικόνες πάνω από τα κελιά.
  if (opts.copyImages !== false) src._images.forEach(im => {
    const c = copy.insertImage(im.blob, im.col, im.row, im.ox, im.oy);
    c.w = im.w; c.h = im.h; c.alt = im.alt;
  });
  copy._inserted = 0;
  return copy;
}

function makeSpreadsheet(name, id, opts) {
  opts = opts || {};
  const sheets = [];
  const ss = {
    _name: name, _locale: opts.locale || 'en_US', _timeZone: 'Europe/Athens',
    getName: () => ss._name, rename: n => { ss._name = String(n); }, getUrl: () => 'https://docs.google.com/spreadsheets/d/' + id + '/edit', getId: () => id,
    // Οι ρυθμίσεις του αρχείου (2.16.3): γλώσσα/χώρα και ζώνη ώρας.
    getSpreadsheetLocale: () => ss._locale, setSpreadsheetLocale: l => { if (!/^[a-z]{2}(_[A-Z]{2})?$/.test(String(l))) throw new Error('bad locale ' + l); ss._locale = l; },
    getSpreadsheetTimeZone: () => ss._timeZone, setSpreadsheetTimeZone: z => { ss._timeZone = z; },
    getSheetByName: n => sheets.find(s => s.getName() === n) || null,
    insertSheet: (n, idx) => {
      if (sheets.find(s => s.getName() === n)) throw new Error('dup sheet ' + n);
      const s = makeSheet(ss, n, nextId++, opts);
      // copyTo (opts.copyTo === false: όπως ένα παλιό Apps Script χωρίς αυτό, για να μένει το PDF όπως πριν).
      if (opts.copyTo !== false) s.copyTo = dest => copySheet(s, dest, opts);
      sheets.push(s);
      return s;
    },
    getSheets: () => sheets,
    deleteSheet: sh => sheets.splice(sheets.indexOf(sh), 1),
    _active: null,
    getActiveSheet: () => ss._active || sheets[0], setActiveSheet: sh => { ss._active = sh; return sh; },
  };
  return ss;
}
function makeContext(opts) {
  opts = opts || {};
  const ss = makeSpreadsheet('KOE App', 'DATA', opts);
  const all = { DATA: ss };
  if (opts.athletes) {
    const sh = ss.insertSheet('Στοιχεία Αθλητών/τριων');
    opts.athletes.forEach((row, i) => sh.getRange(i + 1, 1, 1, row.length).setValues([row]));
  }
  const triggers = [];
  const props = { SWIM_TOKEN: 'tok' };
  // UI: alerts and dialogs are recorded; prompt answers with ui._answer (OK + text) or CANCEL
  const menus = [];
  const makeMenu = name => {
    const m = { name, items: [] };
    m.addItem = (label, fn) => { m.items.push({ label, fn }); return m; };
    m.addSeparator = () => m;
    m.addSubMenu = sub => { m.items.push({ label: sub.name, sub }); return m; };
    m.addToUi = () => { menus.push(m); };
    return m;
  };
  const ui = {
    _alerts: [], _dialogs: [], _answer: null, _menus: menus,
    ButtonSet: { OK: 'OK', OK_CANCEL: 'OK_CANCEL', YES_NO: 'YES_NO' }, Button: { OK: 'OK', CANCEL: 'CANCEL', YES: 'YES', NO: 'NO' },
    alert: (...a) => { ui._alerts.push(a.length > 1 ? a.slice(0, 2).join(': ') : String(a[0])); return 'OK'; },
    prompt: () => ({ getSelectedButton: () => (ui._answer === null ? 'CANCEL' : 'OK'), getResponseText: () => String(ui._answer || '') }),
    showModalDialog: (html, title) => { ui._dialogs.push({ title, html: html._html }); },
    showModelessDialog: (html, title) => { ui._dialogs.push({ title, html: html._html, modeless: true }); },
    createMenu: makeMenu,
  };
  let uuidSeq = 0;
  const drive = makeDrive();
  drive._addSpreadsheet(ss);
  // Ανοίγματα που αποτυγχάνουν (όπως όταν το Google δεν απαντά): id → πόσες φορές ακόμη (Infinity: πάντα).
  const openFails = {}, opens = [];
  const sleeps = [], exports = [], cacheStore = {}, cacheLog = [];
  // Εξαγωγή PDF όπως του Google Sheets: πλάτος = στήλες + 1 px η καθεμία, fit to width, ο αριθμός σελίδας κρατά
  // pdfFooter ίντσες, οι γραμμές δεν κόβονται. Επιστρέφει PDF με το πλήθος των σελίδων.
  const pdf = { footer: opts.pdfFooter === undefined ? 0.2 : opts.pdfFooter };
  function simulatePdf(url) {
    const q = k => { const m = url.match(new RegExp('[?&]' + k + '=([^&]*)')); return m ? decodeURIComponent(m[1]) : null; };
    const gid = +q('gid');
    let sheet = null;
    Object.keys(all).forEach(id => { const s = all[id].getSheets().find(x => x.getSheetId() === gid); if (s) sheet = s; });
    if (!sheet) throw new Error('export: no sheet ' + gid);
    // opts.failExport: η εξαγωγή των φύλλων με τέτοιο όνομα αποτυγχάνει (π.χ. του αντιγράφου της πρώτης σελίδας).
    if (opts.failExport && opts.failExport.test(sheet.getName())) throw new Error('export failed: ' + sheet.getName());
    const r1 = +(q('r1') || 0), c1 = +(q('c1') || 0);
    const r2 = q('r2') !== null ? +q('r2') : sheet.getLastRow(), c2 = q('c2') !== null ? +q('c2') : sheet.getLastColumn();
    let width = 0;
    for (let c = c1 + 1; c <= c2; c++) width += (sheet._colWidths[c] || 100) + 1;
    const H = width * (11.69 - +q('top_margin') - +q('bottom_margin') - pdf.footer) / (8.27 - +q('left_margin') - +q('right_margin'));
    let pages = 1, y = 0;
    const pageStarts = [r1 + 1];
    for (let r = r1 + 1; r <= r2; r++) { const h = sheet._rowHeights[r] || 21; if (y > 0 && y + h > H) { pages++; y = h; pageStarts.push(r); } else y += h; }
    // Τι τυπώνεται: γραφήματα και εικόνες (των γραφημάτων: chart.png) μέσα στην περιοχή του PDF.
    const printedCharts = sheet._charts.filter(ch => ch.pos && ch.pos[0] <= r2).length;
    const chartImages = sheet._images.filter(im => im.blob && im.blob._name === 'chart.png' && im.row <= r2).length;
    // Τα γραφήματα του Kinovea (εικόνες <raceId>_chart-….png).
    const kinoveaCharts = sheet._images.filter(im => im.blob && /_chart-[0-9a-f]{8}\.png$/.test(im.blob._name) && im.row <= r2).length;
    exports.push({ gid, r1, r2, c1, c2, pages, H, name: sheet.getName(), printedCharts, chartImages, kinoveaCharts });
    // Για τα tests της πρώτης σελίδας (2.8.0), χωρίς να αλλάζει η εγγραφή που συγκρίνεται με τις παλιές εκδόσεις.
    Object.defineProperty(exports[exports.length - 1], 'detail', { enumerable: false, value: {
      pageStarts, images: sheet._images.map(im => ({ row: im.row, col: im.col, name: im.blob && im.blob._name, w: im.w, h: im.h,
        // Η εικόνα ενός γραφήματος του Google (getAs): το γράφημά της, όπως ήταν στην εξαγωγή.
        chart: im.blob && im.blob._chart ? chartInfo(sheet, im.blob._chart) : null, blank: !!(im.blob && im.blob._chart && im.blob._bytes.length < 16) })),
      // Τα γραφήματα του Google που τυπώνονται ως γραφήματα (μέσα στην περιοχή του PDF).
      charts: sheet._charts.filter(ch => ch.pos && ch.pos[0] <= r2).map(ch => chartInfo(sheet, ch)),
      cells: Object.assign({}, sheet._cells), rowHeights: Object.assign({}, sheet._rowHeights), merges: sheet._merges.map(m => m.slice()) } });
    let text = '%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count ' + pages + ' >>\nendobj\n';
    for (let i = 0; i < pages; i++) text += (3 + i) + ' 0 obj\n<< /Type /Page /Parent 2 0 R >>\nendobj\n';
    // Γραφήματα: όπως το PDF του Google, με περιοχή σε % ή με τιμές πάνω στις σειρές σχεδιάζεται μόνο ο τίτλος (λίγα bytes).
    sheet._charts.forEach(ch => {
      text += '% chart ' + 'x'.repeat(titleOnly(ch.opts) ? 300 : 6000) + '\n';
    });
    return makeBlob(Array.from(Buffer.from(text, 'latin1')), 'application/pdf', 'export.pdf');
  }
  const consoleLines = [];
  const ctx = {
    // (2.16.6) Τα μηνύματα του script (π.χ. οι χρόνοι κάθε αιτήματος) κρατιούνται (ctx._console), δεν γράφονται στην έξοδο των tests.
    console: Object.assign(Object.create(console), { log: function () { consoleLines.push(Array.from(arguments).join(' ')); } }),
    JSON, Math, Date, Object, Array, String, Number, isFinite,
    SpreadsheetApp: { getActiveSpreadsheet: () => ss, flush: () => {}, BorderStyle: { SOLID: 'solid' },
      getUi: () => ui,
      newDataValidation: () => {
        const v = { _built: false, kind: null, list: null };
        const api = { requireCheckbox: () => { v.kind = 'checkbox'; return api; },
          requireValueInList: (list, show) => { if (!Array.isArray(list)) throw new Error('list'); v.kind = 'list'; v.list = list; return api; },
          build: () => { if (!v.kind) throw new Error('empty validation'); v._built = true; return v; } };
        return api;
      },
      newConditionalFormatRule: () => {
        const r = { _built: false };
        const api = { whenFormulaSatisfied: f => { if (!/^=/.test(f)) throw new Error('formula'); r.formula = f; return api; },
          setBackground: c => { r.bg = c; return api; }, setFontColor: c => { r.color = c; return api; },
          setRanges: rs => { if (!Array.isArray(rs) || !rs.length) throw new Error('ranges'); r.ranges = rs; return api; },
          build: () => { if (!r.formula || !r.ranges) throw new Error('incomplete rule'); r._built = true; return r; } };
        return api;
      },
      openById: id => {
        opens.push(id);
        if (openFails[id] > 0) { openFails[id]--; throw new Error('Service Spreadsheets timed out while accessing document with id ' + id + '.'); }
        if (!all[id]) throw new Error('no ss ' + id);
        return all[id];
      },
      create: name => { const n = makeSpreadsheet(name, 'R' + Object.keys(all).length, opts); n.insertSheet('Sheet1'); all[n.getId()] = n; drive._addSpreadsheet(n); return n; } },
    Logger: { log: () => {} },
    PropertiesService: { getScriptProperties: () => ({ getProperty: k => props[k] || null, setProperty: (k, v) => { props[k] = v; }, deleteProperty: k => { delete props[k]; } }) },
    LockService: { getScriptLock: () => ({ waitLock: () => {}, releaseLock: () => {} }) },
    // opts.cache: η προσωρινή μνήμη του script (CacheService), με τις κλήσεις της· χωρίς αυτό δεν υπάρχει (όπως πριν).
    CacheService: opts.cache ? { getScriptCache: () => {
      // Όπως το Apps Script: κλειδί ως 250 χαρακτήρες, τιμή ως 100 KB (UTF-8).
      const check = (k, v) => {
        if (typeof k !== 'string' || k.length > 250) throw new Error('cache: key');
        if (typeof v !== 'string') throw new Error('cache: not a string');
        if (Buffer.byteLength(v, 'utf8') > 100 * 1024) throw new Error('cache: too big');
      };
      const has = k => Object.prototype.hasOwnProperty.call(cacheStore, k);
      return {
        get: k => { cacheLog.push(['get', k]); return has(k) ? cacheStore[k] : null; },
        getAll: ks => { cacheLog.push(['getAll', ks.length]); const o = {}; ks.forEach(k => { if (has(k)) o[k] = cacheStore[k]; }); return o; },
        put: (k, v, t) => { check(k, v); cacheLog.push(['put', k, t]); cacheStore[k] = v; },
        putAll: (o, t) => { Object.keys(o).forEach(k => check(k, o[k])); cacheLog.push(['putAll', Object.keys(o).length, t]);
          Object.keys(o).forEach(k => { cacheStore[k] = o[k]; }); } };
    } } : undefined,
    ContentService: { createTextOutput: t => ({ text: t, setMimeType() { return this; } }), MimeType: { JSON: 'json' } },
    // Η ώρα είναι πάντα 09/10/2026 23:59:00 (ίδια σε κάθε εκτέλεση), γραμμένη με το μοτίβο (yyyy MM dd HH mm ss).
    Utilities: { formatDate: (d, tz, pattern) => String(pattern || 'dd/MM/yyyy HH:mm:ss').replace(/yyyy|MM|dd|HH|mm|ss/g, k => ({ yyyy: '2026', MM: '10', dd: '09', HH: '23', mm: '59', ss: '00' })[k]), getUuid: () => 'uuid-' + (++uuidSeq) + '-0000',
      base64Decode: d => Array.from(Buffer.from(String(d), 'base64')), base64Encode: b => Buffer.from(b).toString('base64'),
      newBlob: (bytes, type, name) => makeBlob(bytes, type, name), sleep: ms => { sleeps.push(ms); },
      // gzip όπως το Apps Script: το ungzip θέλει blob τύπου application/x-gzip.
      gzip: (blob, name) => makeBlob(Array.from(require('zlib').gzipSync(Buffer.from(blob.getBytes()))), 'application/x-gzip', name || (blob.getName() + '.gz')),
      ungzip: blob => { if (blob.getContentType() !== 'application/x-gzip') throw new Error('Invalid argument: blob is not application/x-gzip');
        return makeBlob(Array.from(require('zlib').gunzipSync(Buffer.from(blob.getBytes()))), 'application/octet-stream', String(blob.getName()).replace(/\.gz$/, '')); },
      DigestAlgorithm: { MD5: 'md5' },
      // Όπως το Apps Script: bytes με πρόσημο (-128…127).
      computeDigest: (alg, text) => Array.from(require('crypto').createHash(alg).update(String(text), 'utf8').digest()).map(b => (b > 127 ? b - 256 : b)) },
    Charts: { ChartType: { RADAR: 'radar' },
      ChartHiddenDimensionStrategy: { IGNORE_BOTH: 'IGNORE_BOTH', IGNORE_ROWS: 'IGNORE_ROWS', IGNORE_COLUMNS: 'IGNORE_COLUMNS', SHOW_BOTH: 'SHOW_BOTH' } },
    HtmlService: { createHtmlOutput: html => { const o = { _html: String(html) }; o.setWidth = () => o; o.setHeight = () => o; return o; } },
    Session: { getScriptTimeZone: () => 'Europe/Athens' },
    DriveApp: drive,
    UrlFetchApp: { fetch: url => {
      const blob = /\/export\?format=pdf/.test(url) ? simulatePdf(url) : makeBlob([], 'application/octet-stream', 'x');
      return { getResponseCode: () => 200, getBlob: () => blob };
    } },
    ScriptApp: { getOAuthToken: () => 'oauth', getProjectTriggers: () => triggers, deleteTrigger: t => triggers.splice(triggers.indexOf(t), 1),
      newTrigger: fn => ({ forSpreadsheet: () => ({ onOpen: () => ({ create: () => triggers.push({ getHandlerFunction: () => fn }) }) }) }) },
  };
  vm.createContext(ctx);
  vm.runInContext(src, ctx);
  if (srcV2) vm.runInContext(srcV2, ctx);
  ctx._ss = ss; ctx._all = all; ctx._triggers = triggers; ctx._drive = drive; ctx._ui = ui; ctx._props = props;
  ctx._sleeps = sleeps; ctx._exports = exports; ctx._pdf = pdf; ctx._cache = { store: cacheStore, log: cacheLog }; ctx._console = consoleLines;
  ctx._openFails = openFails; ctx._opens = opens;
  return ctx;
}
module.exports = { makeContext };
