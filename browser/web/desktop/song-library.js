// Preview music fades out on confirmation; the selected SongId remains available.
const catalog = [
  { title: "Hedwig's Theme", subtitle: "海德薇主题曲 · 中阶连环施法", playable: true },
  { title: "Harry's Wondrous World", subtitle: "哈利的奇妙世界 · 进阶密集咒舞", playable: true },
  { title: "Christmas at Hogwarts", subtitle: "霍格沃茨的圣诞节 · 中阶烛光咒环", playable: true }
].map((song) => ({
  ...song,
  cover: `/music/${encodeURIComponent(song.title)}.jpg`,
  audio: `/music/${encodeURIComponent(song.title)}.mp3`
}));

export function initSongLibrary({ onCancel, onSelect }) {
  const get = (id) => document.getElementById(id);
  const screen = get("library");
  const audio = get("song-audio");
  const deck = get("record-deck");
  const dots = get("song-dots");
  let songs = catalog.slice(), records = [], historyMode = false;
  const selectedIds = { play: "", history: "" };
  const currentIds = { play: catalog[0].title, history: catalog[0].title };
  let current = 0;
  const variant = get("hedwig-chart-variant");
  const trialId = "Hedwig's Theme - Wide Swing Trial";
  const isTrial = () => songs[current].title === catalog[0].title && variant.value === "wide-swing";
  const chartId = () => isTrial() ? trialId : songs[current].title;
  let loaded = "";
  let playRequest = 0;
  let audioContext = null, previewGain = null;
  let fadeTimer = null, fadeInterval = null;
  audio.volume = 0.6;

  function cancelFade() {
    clearTimeout(fadeTimer);
    clearInterval(fadeInterval);
    fadeTimer = fadeInterval = null;
    if (previewGain) previewGain.gain.cancelScheduledValues(audioContext.currentTime);
  }

  function stopPreview() {
    cancelFade();
    if (previewGain) previewGain.gain.setValueAtTime(0, audioContext.currentTime);
    ++playRequest;
    audio.pause();
    if (audio.readyState > 0) audio.currentTime = 0;
    setStatus("已停止试听");
    updateProgress();
  }

  function preparePlayback() {
    cancelFade();
    audio.volume = 0.6;
    if (!audioContext && window.AudioContext) {
      audioContext = new AudioContext();
      previewGain = audioContext.createGain();
      audioContext.createMediaElementSource(audio).connect(previewGain);
      previewGain.connect(audioContext.destination);
    }
    if (previewGain) {
      previewGain.gain.setValueAtTime(1, audioContext.currentTime);
      void audioContext.resume().catch(() => {});
    }
  }

  function fadeOutPreview() {
    cancelFade();
    ++playRequest;
    if (audio.paused) { stopPreview(); return; }
    if (previewGain) {
      // The audio clock keeps the fade smooth even when Unity takes focus.
      const now = audioContext.currentTime;
      previewGain.gain.setValueAtTime(previewGain.gain.value, now);
      previewGain.gain.linearRampToValueAtTime(0, now + 1);
    } else {
      const start = performance.now(), volume = audio.volume;
      fadeInterval = setInterval(() => {
        audio.volume = volume * Math.max(0, 1 - (performance.now() - start) / 1000);
      }, 25);
    }
    fadeTimer = setTimeout(stopPreview, 1000);
  }

  function buildRecords() {
    deck.replaceChildren();
    dots.replaceChildren();
    records = songs.map((song, index) => {
      const card = document.createElement("button");
      card.className = "record-card";
      card.setAttribute("aria-label", `${song.audio ? "试听" : "选择"} ${song.title}`);
      const vinyl = document.createElement("span");
      vinyl.className = "vinyl";
      const cover = document.createElement("img");
      cover.src = song.cover;
      cover.alt = "";
      cover.draggable = false;
      vinyl.append(cover);
      const caption = document.createElement("span");
      caption.className = "record-caption";
      caption.textContent = song.title;
      card.append(vinyl, caption);
      card.addEventListener("click", () => preview(index));
      deck.append(card);

      const dot = document.createElement("button");
      dot.setAttribute("aria-label", `${song.audio ? "试听" : "选择"} ${song.title}`);
      dot.addEventListener("click", () => preview(index));
      dots.append(dot);
      return { card, dot };
    });
  }

  function time(seconds) {
    if (!Number.isFinite(seconds)) return "--:--";
    return `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, "0")}`;
  }

  function updateProgress() {
    get("song-elapsed").textContent = time(audio.currentTime);
    get("song-duration").textContent = time(audio.duration);
    get("song-progress").value = audio.duration > 0 ? audio.currentTime / audio.duration : 0;
  }

  function setStatus(message) {
    get("preview-status").textContent = message;
  }

  function updatePlayback() {
    const playing = !audio.paused && !audio.error;
    screen.classList.toggle("is-playing", playing);
    get("preview-toggle").textContent = playing ? "Ⅱ" : "▶";
    get("preview-toggle").setAttribute("aria-label", playing ? "暂停试听" : "播放试听");
  }

  async function play() {
    preparePlayback();
    const request = ++playRequest;
    setStatus("正在加载音乐…");
    try {
      await audio.play();
      if (request === playRequest) setStatus("正在播放 · 循环聆听");
    } catch (error) {
      if (request !== playRequest || error.name === "AbortError") return;
      setStatus(error.name === "NotAllowedError"
        ? "点击播放按钮，开启音乐试听"
        : "音乐暂时无法播放，请点击播放重试");
    }
    updatePlayback();
  }

  function render() {
    records.forEach(({ card, dot }, index) => {
      const offset = (index - current + songs.length) % songs.length;
      card.hidden = offset !== 0 && offset !== 1 && offset !== songs.length - 1;
      card.dataset.position = offset === 0 ? "center" : offset === 1 ? "right" : "left";
      card.setAttribute("aria-pressed", String(index === current));
      dot.setAttribute("aria-pressed", String(index === current));
    });
    const number = String(current + 1).padStart(2, "0");
    get("library-count").textContent = `${number} / ${String(songs.length).padStart(2, "0")}`;
    get("song-number").textContent = `TRACK ${number}`;
    get("song-title").textContent = songs[current].title;
    get("hedwig-variant-control").hidden = songs[current].title !== catalog[0].title;
    get("song-subtitle").textContent = isTrial() ? "28 秒动作实验 · 大幅横扫与斜切" : songs[current].subtitle;
    get("select-song").setAttribute("aria-label", `${historyMode ? "查看战绩" : "选择此曲"}：${chartId()}`);
    get("select-song").disabled = !historyMode && !songs[current].playable;
    get("select-song").textContent = historyMode ? "查看战绩 ↗" :
      songs[current].playable ? "选择此曲 ↗" : "仅供试听 · 暂无谱面";
    if (!historyMode && isTrial()) get("select-song").textContent = "试玩大幅挥动片段 ↗";
    get("preview-toggle").disabled = !songs[current].audio;
  }

  function preview(index) {
    current = (index + songs.length) % songs.length;
    currentIds[historyMode ? "history" : "play"] = chartId();
    render();
    const source = isTrial() ? "/music/hedwig-wide-swing-trial.ogg" : songs[current].audio;
    if (!source) {
      stopPreview();
      loaded = "";
      get("song-elapsed").textContent = "0:00";
      get("song-duration").textContent = "--:--";
      get("song-progress").value = 0;
      setStatus("旧版曲目暂无试听音频");
      return;
    }
    if (loaded !== source) {
      ++playRequest;
      audio.pause();
      audio.src = source;
      loaded = source;
      updateProgress();
    }
    void play();
  }

  function cancel() {
    stopPreview();
    screen.hidden = true;
    onCancel();
  }

  function togglePlayback() {
    if (!songs[current].audio) return;
    if (audio.paused) {
      if (audio.error) audio.load();
      void play();
    } else {
      ++playRequest;
      audio.pause();
      setStatus("已暂停");
    }
  }

  get("song-prev").addEventListener("click", () => preview(current - 1));
  get("song-next").addEventListener("click", () => preview(current + 1));
  get("preview-toggle").addEventListener("click", togglePlayback);
  get("library-back").addEventListener("click", cancel);
  variant.addEventListener("change", () => preview(current));
  get("select-song").addEventListener("click", () => {
    if (screen.hidden || (!historyMode && !songs[current].playable)) return;
    selectedIds[historyMode ? "history" : "play"] = chartId();
    fadeOutPreview();
    screen.hidden = true;
    onSelect();
  });
  document.addEventListener("keydown", (event) => {
    if (screen.hidden || event.altKey || event.ctrlKey || event.metaKey) return;
    if (event.target !== variant && (event.key === "ArrowLeft" || event.key === "ArrowRight")) {
      event.preventDefault();
      preview(current + (event.key === "ArrowLeft" ? -1 : 1));
    } else if (event.key === "Escape") {
      event.preventDefault();
      cancel();
    }
  });
  audio.addEventListener("timeupdate", updateProgress);
  audio.addEventListener("loadedmetadata", updateProgress);
  audio.addEventListener("play", updatePlayback);
  audio.addEventListener("pause", updatePlayback);
  audio.addEventListener("waiting", () => setStatus("正在缓冲音乐…"));
  audio.addEventListener("playing", () => setStatus("正在播放 · 循环聆听"));
  audio.addEventListener("error", () => {
    setStatus("音乐暂时无法播放，请点击播放重试");
    updatePlayback();
  });

  return {
    getSelectedSongId() { return selectedIds[historyMode ? "history" : "play"]; },
    stop: stopPreview,
    open({ history = false, extraSongs = [] } = {}) {
      historyMode = history;
      songs = catalog.slice();
      if (history) {
        for (const title of new Set(extraSongs)) {
          if (title !== trialId && !songs.some(song => song.title === title)) {
            songs.push({ title, subtitle: "旧版记录 · 暂无试听音频", playable: false, cover: "/pics/Logo.png", audio: "" });
          }
        }
      }
      const mode = history ? "history" : "play";
      const lastId = selectedIds[mode] || currentIds[mode];
      const album = lastId === trialId ? catalog[0].title : lastId;
      current = Math.max(0, songs.findIndex(song => song.title === album));
      variant.value = lastId === trialId ? "wide-swing" : "full";
      loaded = "";
      buildRecords();
      get("library-title").textContent = history ? "战绩查询" : "曲库与谱面";
      get("library-mode").textContent = history ? "选择曲目，查看历次战绩" : "转动唱片，唤醒属于你的旋律";
      screen.hidden = false;
      preview(current);
      get("select-song").focus({ preventScroll: true });
    }
  };
}
