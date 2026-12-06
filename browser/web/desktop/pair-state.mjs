export function phoneUrl(data, player) {
  if (data?.lanAvailable === false || data?.tunnel?.state !== 'ready') return '';
  try {
    const url = new URL(data?.players?.[player]?.url);
    if (url.protocol !== 'https:' || url.pathname !== '/phone' ||
        url.searchParams.get('player') !== player || url.username || url.password) return '';
    if (data.tunnel.mode === 'hosted') {
      const token = new URLSearchParams(url.hash.slice(1)).get('token');
      return url.origin === data.tunnel.baseUrl && url.searchParams.get('room') && token ? url.href : '';
    }
    return url.searchParams.get('token') ? url.href : '';
  } catch { return ''; }
}

export function pairingNotice(info) {
  if (!info) return '暂时无法读取本机连接状态，正在重新连接。若服务已关闭，请重新启动整合试玩。';
  if (info.lanAvailable === false)
    return '请先让电脑连接 Wi-Fi 或热点，再重新启动整合试玩以更新局域网地址。';
  const tunnel = info.tunnel || {};
  const message = tunnel.message || '正在等待手机 HTTPS 扫码入口。';
  const seconds = Math.ceil(Number(tunnel.retryInSeconds));
  return seconds > 0 ? message + ' 距离下次尝试约 ' + seconds + ' 秒。' : message;
}

// Only expose an image after the request for the currently selected seat has loaded.
// AI辅助：配对页切换席位或入口失效后，丢弃旧二维码迟到的加载结果。
export function qrDisplay(image, container = image) {
  let url = '';
  return function update(info, player) {
    const next = phoneUrl(info, player);
    if (next !== url) {
      url = next;
      container.hidden = true;
      const previous = image;
      image = previous.ownerDocument.createElement('img');
      image.id = previous.id;
      image.alt = previous.alt;
      image.hidden = container === previous;
      previous.replaceWith(image);
      if (container === previous) container = image;
      if (next) {
        const loading = image;
        loading.alt = player + ' 手机控制二维码';
        loading.onload = () => { if (image === loading) container.hidden = false; };
        loading.onerror = () => {
          if (image === loading) {
            container.hidden = true;
            url = ''; // Retry on the next successful /info poll.
            loading.onload = loading.onerror = null;
            loading.removeAttribute('src');
          }
        };
        loading.src = '/qr.png?player=' + player + '&v=' + Date.now();
      }
    }
    return next;
  };
}

// Poll serially. Leaving the room cancels both the pending request and its next refresh.
export function watchPairing(render) {
  let stopped = false, nextPoll, active;
  async function refresh() {
    active = new AbortController();
    const deadline = setTimeout(() => active.abort(), 5000);
    let info = null;
    try {
      const response = await fetch('/info', {cache:'no-store', signal:active.signal});
      if (response.ok) info = await response.json();
    } catch {
      // A failed request invalidates any previously displayed pairing link.
    } finally {
      clearTimeout(deadline);
    }
    if (stopped) return;
    render(info);
    nextPoll = setTimeout(refresh, 1000);
  }
  refresh();
  return () => { stopped = true; clearTimeout(nextPoll); active.abort(); };
}

export function playerStatus(state) {
  if (state?.unityLive) return { text: '游戏已收到动作，可以试玩', connected: true };
  const rtc = state?.rtc || {};
  if (rtc.connection === 'connected') return {
    text: rtc.directMessages > 0 ? '手机已直连，等待游戏接收' : '已直连，等待传感器数据',
    connected: false
  };
  if (rtc.connection === 'connecting' || rtc.ice === 'checking')
    return { text: '正在建立动作连接', connected: false };
  if (['disconnected', 'failed', 'closed'].includes(rtc.connection))
    return { text: '连接已中断，等待重连', connected: false };
  return { text: '等待手机连接', connected: false };
}
