const get = (id) => document.getElementById(id);
const dialog = get('update-dialog');
let token = '', timer = null, installing = false, generation = 0;
const size = (n) => `${(Number(n || 0) / 1048576).toFixed(1)} MB`;

function render(data) {
  token = data.token;
  get('update-version').textContent = `当前版本：${data.version}${data.availableVersion ? ` → ${data.availableVersion}` : ''}`;
  get('update-message').textContent = data.message;
  get('update-notes').textContent = data.notes || '';
  get('update-notes').hidden = !data.notes;
  get('update-retry').disabled = data.busy;
  get('update-install').hidden = data.state !== 'available';
  get('update-progress').hidden = data.state !== 'downloading';
  get('update-progress').value = data.bytes ? data.downloaded / data.bytes : 0;
  get('update-size').textContent = data.state === 'downloading'
    ? `${size(data.downloaded)} / ${size(data.bytes)}`
    : data.state === 'available' ? `需下载 ${size(data.bytes)}，更新 ${data.changedFiles} 个文件。` : '';
  if (data.state === 'installing') installing = true;
  else if (['complete', 'rolled_back', 'error', 'restart_needed'].includes(data.state)) installing = false;
}

async function poll(current) {
  try {
    const response = await fetch('/updates/state', { cache: 'no-store', signal: AbortSignal.timeout(5000) });
    if (!response.ok) throw new Error();
    const data = await response.json();
    if (current !== generation) return;
    render(data);
  } catch {
    if (current !== generation) return;
    get('update-message').textContent = installing ? '正在安装并重启连接服务，请稍候。若长时间未恢复，请双击“启动网页试玩.cmd”。' : '连接服务暂时不可用，请先启动试玩。';
  } finally {
    if (dialog.open && current === generation) timer = setTimeout(() => poll(current), 900);
  }
}

async function command(action) {
  get('update-retry').disabled = true;
  get('update-install').hidden = true;
  try {
    const response = await fetch(`/updates/${action}`, { method: 'POST', headers: { 'X-Wand-Update-Token': token } });
    if (!response.ok) throw new Error(`操作未开始（${response.status}），请重新检查更新。`);
    if (action === 'install') installing = true;
  } catch (error) {
    get('update-message').textContent = error.message || '更新服务暂时不可用。';
    get('update-retry').disabled = false;
  }
}

async function open() {
  if (!dialog.open) dialog.showModal();
  clearTimeout(timer);
  const current = ++generation;
  await poll(current);
  if (token && !get('update-retry').disabled) await command('check');
}
get('check-updates').addEventListener('click', open);
get('update-retry').addEventListener('click', () => command('check'));
get('update-install').addEventListener('click', () => {
  if (confirm('下载完成后将关闭本次游戏并安装更新，随后自动重启。确定继续吗？')) command('install');
});
dialog.addEventListener('close', () => { generation++; clearTimeout(timer); });
if (new URLSearchParams(location.search).has('updates')) open();
