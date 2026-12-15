// usage: node .claude/skills/code-health/scripts/unused.js [repo root]
// Lists production declarations whose name appears nowhere else in the repo (dead-code candidates) and those only the
// tests use. Text search, not a compiler: every line is a candidate to confirm with rg, never a verdict.
// Private members are left to the build (IDE0051 / IDE0052 warn about them).
const fs = require('fs');
const path = require('path');

const root = path.resolve(process.argv[2] ?? '.');
const skipDir = /(^|[\\/])(bin|obj|node_modules|Migrations|wwwroot|\.git|\.claude|TestResults)([\\/]|$)/;
const isTest = f => /(^|[\\/])(Tests|UnitTests|[^\\/]*\.Tests)[\\/]/.test(f);

function walk(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (skipDir.test(path.relative(root, p))) continue;
    if (e.isDirectory()) walk(p, out);
    else if (/\.(cs|razor|xaml|json|cshtml)$/.test(e.name)) out.push(p);
  }
  return out;
}

const files = walk(root).map(f => ({ file: path.relative(root, f).replaceAll('\\', '/'), text: fs.readFileSync(f, 'utf8') }));
const code = files.filter(f => /\.(cs|razor)$/.test(f.file));

// Names the runtime or a framework finds by convention or reflection, not by a reference in the code.
const conventional = new Set([
  'Main', 'Program', 'Dispose', 'DisposeAsync', 'ToString', 'Equals', 'GetHashCode', 'Deconstruct', 'App', 'Routes',
  'BuildRenderTree', 'OnInitialized', 'OnInitializedAsync', 'OnParametersSet', 'OnParametersSetAsync', 'OnAfterRender',
  'OnAfterRenderAsync', 'SetParametersAsync', 'Configure', 'ConfigureServices', 'Up', 'Down', 'BuildTargetModel',
  'OnModelCreating', 'InitializeAsync', 'ExecuteAsync', 'StartAsync', 'StopAsync', 'CreateMauiApp', 'OnStart',
  'OnSleep', 'OnResume', 'OnAppearing', 'OnDisappearing', 'OnNavigatedTo', 'ApplyQueryAttributes', 'Convert',
  'ConvertBack', 'InvokeAsync', 'SendAsync', 'MapDefaultEndpoints', 'AddServiceDefaults', 'Value',
]);

// Declarations whose use the text search can't see: JSON wire types and entities (serializer, EF), component
// parameters, generated MVVM members, test methods, operators and overrides.
const skipLine = /\boverride\b|\boperator\b|\[(Parameter|CascadingParameter|SupplyParameterFromQuery|SupplyParameterFromForm|JsonPropertyName|Fact|Theory|ObservableProperty|RelayCommand|LoggerMessage|Inject|JSInvokable|Key|Required)\b/;
const wireOrEntity = f => /^(Archery\.Client\/Models|Archery\.Data\/Models)\//.test(f);
// Types a framework creates on its own: Android activities, EF's design-time factory.
const frameworkType = /:\s*.*\b(IDesignTimeDbContextFactory|MauiAppCompatActivity|WebAuthenticatorCallbackActivity|MauiApplication|Activity)\b/;
// Enums whose values reach the UI through Enum.GetValues (pickers, filters), so a value needs no reference.
const listedEnums = new Set(files.flatMap(f => [...f.text.matchAll(/Enum\.GetValues<(\w+)>/g)].map(m => m[1])));

const typeDecl = /\b(?:class|record|struct|interface|enum|union)\s+([A-Z]\w*)/g;
const memberDecl = /^\s*(?:public|internal|protected)\s+(?:(?:static|virtual|async|sealed|abstract|partial|readonly|required|new|extern|unsafe)\s+)*(?!class\b|record\b|struct\b|interface\b|enum\b|union\b|delegate\b|event\b)[\w<>\[\]?,.() ]+?\s+([A-Z]\w*)\s*(?:<[^>]*>)?\s*(?:\(|\{|=>|=|;)/;

const decls = [];
for (const { file, text } of code) {
  if (isTest(file)) continue;
  const lines = text.split(/\r?\n/);
  const component = file.endsWith('.razor') ? path.basename(file, '.razor') : null;
  if (component && component !== '_Imports' && !/^@page\b/m.test(text)) decls.push({ kind: 'component', name: component, file, line: 1 });

  let enumOpen = null;
  // Public instance members of a type that implements an interface are usually that interface, called through it.
  const implementsInterface = /\b(?:class|record)\s+\w+[^:\n]*:[^\n{]*\bI[A-Z]\w+/.test(text);
  lines.forEach((line, i) => {
    if (skipLine.test(line) || (i > 0 && skipLine.test(lines[i - 1]))) return;
    for (const m of line.matchAll(typeDecl)) {
      // A static class is used through its (extension) methods, which are checked one by one instead.
      const skipType = /\b(private|file|static)\b/.test(line) || frameworkType.test(line) || /^\s*\[/.test(lines[i - 1] ?? '');
      if (!skipType) decls.push({ kind: 'type', name: m[1], file, line: i + 1 });
      if (/\benum\b/.test(line)) enumOpen = wireOrEntity(file) || listedEnums.has(m[1]) ? '' : m[1];
    }
    if (enumOpen === '') { if (line.includes('}')) enumOpen = null; return; }
    if (enumOpen) {
      const body = line.replace(/.*\{/, '').replace(/\}.*/, '').replace(/\benum\s+\w+/, '');
      for (const v of body.split(',').map(s => s.trim().replace(/\s*=.*$/, '')).filter(s => /^[A-Z]\w*$/.test(s)))
        decls.push({ kind: `${enumOpen} value`, name: v, owner: enumOpen, file, line: i + 1 });
      if (line.includes('}')) enumOpen = null;
      return;
    }
    if (wireOrEntity(file)) return;
    const m = line.match(memberDecl);
    const viaInterface = implementsInterface && /^\s*public\s/.test(line) && !/\bstatic\b/.test(line);
    if (m && !viaInterface && !conventional.has(m[1]) && !/\b(class|record|struct)\b/.test(line))
      decls.push({ kind: 'member', name: m[1], file, line: i + 1 });
  });
}

const count = (re, pred) => files.filter(pred).reduce((n, f) => n + (f.text.match(re)?.length ?? 0), 0);
const unused = [], testOnly = [];
for (const d of decls) {
  if (conventional.has(d.name)) continue;
  // An enum value is used as Owner.Value; anything else as its bare name (also from XAML, JSON and markup).
  const re = d.owner ? new RegExp(`\\b${d.owner}\\.${d.name}\\b`, 'g') : new RegExp(`\\b${d.name}\\b`, 'g');
  const own = d.owner || d.kind === 'component' ? 0 : 1; // the declaration itself (a component's is its file name)
  const prod = count(re, f => !isTest(f.file)) - own;
  const tests = count(re, f => isTest(f.file));
  if (prod > 0) continue;
  (tests > 0 ? testOnly : unused).push(d);
}

const show = d => `  ${d.kind.padEnd(22)} ${d.name.padEnd(40)} ${d.file}:${d.line}`;
console.log(`== Declared but not referenced anywhere else (${unused.length}): confirm with rg, then delete or explain`);
unused.forEach(d => console.log(show(d)));
console.log(`\n== Referenced only by tests (${testOnly.length}): dead in production, or a seam the tests need`);
testOnly.forEach(d => console.log(show(d)));
