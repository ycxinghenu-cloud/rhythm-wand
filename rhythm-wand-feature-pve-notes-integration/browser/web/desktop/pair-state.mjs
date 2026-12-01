// Read the existing /info contract. No phone protocol, seat ownership or RTC changes.
export function phoneUrl(data, player) {
  if (data?.lanAvailable === false) return '';
  try {
    const url = new URL(data?.players?.[player]?.url);
    return url.protocol === 'https:' && url.pathname === '/phone' &&
      url.searchParams.get('player') === player && Boolean(url.searchParams.get('token'))
      ? url.href : '';
  } catch { return ''; }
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
