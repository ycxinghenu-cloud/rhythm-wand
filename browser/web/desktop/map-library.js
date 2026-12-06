// Map carousel mirrors the song library's record deck, with square scene thumbnails.
// Scene ids must match battle_launcher.py's SCENES and Unity's PveBattleSession.SceneIds.
const maps = [
  { id: "GreatHall",       name: "礼堂", subtitle: "金色礼堂 · 烛火与星辉流转" },
  { id: "ForbiddenForest", name: "禁林", subtitle: "幽暗禁林 · 巨怪的领地" },
  { id: "Chamber",         name: "密室", subtitle: "古老密室 · 蛇影悄然游走" },
  { id: "BattleBridge",    name: "石桥", subtitle: "破败石桥 · 摄魂怪盘旋" },
].map((map) => ({ ...map, cover: `/maps/${map.id}.jpg` }));

// AI辅助：协助接入队友的选图界面，使网页选出的场景标识能传给启动服务和Unity。
export function initMapLibrary({ onCancel, onSelect }) {
  const get = (id) => document.getElementById(id);
  const screen = get("map");
  const deck = get("map-deck");
  const dots = get("map-dots");
  let current = 0;
  let selected = -1;

  const cards = maps.map((map, index) => {
    const card = document.createElement("button");
    card.className = "map-card";
    card.setAttribute("aria-label", `选择场景 ${map.name}`);
    const thumb = document.createElement("span");
    thumb.className = "map-thumb";
    const img = document.createElement("img");
    img.src = map.cover;
    img.alt = "";
    img.draggable = false;
    thumb.append(img);
    const caption = document.createElement("span");
    caption.className = "map-caption";
    caption.textContent = map.name;
    card.append(thumb, caption);
    card.addEventListener("click", () => focusMap(index));
    deck.append(card);

    const dot = document.createElement("button");
    dot.setAttribute("aria-label", `选择场景 ${map.name}`);
    dot.addEventListener("click", () => focusMap(index));
    dots.append(dot);
    return { card, dot };
  });

  function render() {
    cards.forEach(({ card, dot }, index) => {
      const offset = (index - current + maps.length) % maps.length;
      card.hidden = offset > 1 && offset < maps.length - 1;
      card.dataset.position = offset === 0 ? "center" : offset === 1 ? "right" : "left";
      card.setAttribute("aria-pressed", String(index === current));
      dot.setAttribute("aria-pressed", String(index === current));
    });
    const number = String(current + 1).padStart(2, "0");
    get("map-count").textContent = `${number} / ${String(maps.length).padStart(2, "0")}`;
    get("map-number").textContent = `BATTLEGROUND ${number}`;
    get("map-name").textContent = maps[current].name;
    get("map-subtitle").textContent = maps[current].subtitle;
    get("select-map").setAttribute("aria-label", `进入场景：${maps[current].name}`);
  }

  function focusMap(index) {
    current = (index + maps.length) % maps.length;
    render();
  }

  function cancel() {
    screen.hidden = true;
    onCancel();
  }

  get("map-prev").addEventListener("click", () => focusMap(current - 1));
  get("map-next").addEventListener("click", () => focusMap(current + 1));
  get("map-back").addEventListener("click", cancel);
  get("select-map").addEventListener("click", () => {
    if (screen.hidden) return;
    selected = current;
    screen.hidden = true;
    onSelect();
  });
  document.addEventListener("keydown", (event) => {
    if (screen.hidden || event.altKey || event.ctrlKey || event.metaKey) return;
    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      event.preventDefault();
      focusMap(current + (event.key === "ArrowLeft" ? -1 : 1));
    } else if (event.key === "Escape") {
      event.preventDefault();
      cancel();
    }
  });

  return {
    getSelectedScene() { return selected < 0 ? maps[0].id : maps[selected].id; },
    open() {
      screen.hidden = false;
      if (selected < 0) selected = 0;
      current = selected;
      render();
      get("select-map").focus({ preventScroll: true });
    }
  };
}
