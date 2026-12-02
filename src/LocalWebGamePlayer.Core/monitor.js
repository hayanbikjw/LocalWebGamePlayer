// LocalWebGamePlayer가 HTML에 삽입하는 스크립트.
// 탭이 열려 있는 동안 WebSocket을 유지해, 앱이 게임 종료를 알 수 있게 한다.
(() => {
  if (window.__lwgpMonitor) return;
  window.__lwgpMonitor = true;

  let socket = null;
  let leaving = false;
  let stopped = false;

  function connect() {
    if (socket || leaving || stopped) return;

    const current = new WebSocket(`ws://${location.host}/__lwgp/session`);
    socket = current;

    current.onmessage = (event) => {
      if (event.data !== 'stop') return;
      stopped = true;
      showStopped();
    };

    current.onclose = () => {
      if (socket !== current) return;
      socket = null;
      if (!leaving && !stopped) setTimeout(connect, 1000);
    };
  }

  // 게임 화면과 소리까지 완전히 내리기 위해 다른 문서로 이동한다.
  function showStopped() {
    if (window !== window.top) return;
    const page = '<!doctype html><meta charset="utf-8"><title>게임 중지됨</title>'
      + '<body style="font-family:sans-serif;display:grid;place-items:center;height:90vh;margin:0;'
      + 'background:#202020;color:#eee"><p>게임이 중지되었습니다. 이 탭을 닫아 주세요.</p>';
    location.replace(URL.createObjectURL(new Blob([page], { type: 'text/html' })));
  }

  addEventListener('pagehide', () => {
    leaving = true;
    const current = socket;
    socket = null;
    current?.close();
  });

  addEventListener('pageshow', () => {
    leaving = false;
    connect();
  });

  connect();
})();
