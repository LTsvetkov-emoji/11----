"use strict";

const canvas = document.getElementById("game");
const ctx = canvas.getContext("2d");

const TILE = 24;
const COLS = 26;
const ROWS = 26;
const DIR = {
  up: { x: 0, y: -1 },
  down: { x: 0, y: 1 },
  left: { x: -1, y: 0 },
  right: { x: 1, y: 0 }
};

const EMPTY = 0;
const BRICK = 1;
const STEEL = 2;
const WATER = 3;
const BUSH = 4;

let map;
let player;
let enemies = [];
let bullets = [];
let particles = [];
let score = 0;
let lives = 3;
let wave = 1;
let gameState = "ready";
let baseDestroyed = false;
let lastTime = 0;
let enemySpawnTimer = 0;
let keys = {};

const base = { x: 13, y: 24 };

function createMap() {
  map = Array.from({ length: ROWS }, () => Array(COLS).fill(EMPTY));

  for (let y = 3; y < 20; y += 4) {
    for (let x = 2; x < COLS - 2; x += 4) {
      if (x === 12 && y > 15) continue;
      const pattern = (x + y) % 3;
      if (pattern === 0) {
        map[y][x] = BRICK;
        map[y][x + 1] = BRICK;
        map[y + 1][x] = BRICK;
      } else if (pattern === 1) {
        map[y][x] = STEEL;
        map[y][x + 1] = STEEL;
      } else {
        map[y][x] = WATER;
        map[y][x + 1] = WATER;
      }
    }
  }

  // Eagle and its brick protection.
  base.x = 13;
  base.y = 24;
  map[25][12] = BRICK;
  map[25][13] = BRICK;
  map[25][14] = BRICK;
  map[24][12] = BRICK;
  map[24][14] = BRICK;
  map[23][12] = BUSH;
  map[23][13] = BUSH;
  map[23][14] = BUSH;

  // Bushes are passable and draw on top of movement.
  map[17][4] = BUSH;
  map[17][5] = BUSH;
  map[17][6] = BUSH;
  map[11][19] = BUSH;
  map[11][20] = BUSH;
  map[12][19] = BUSH;
}

function resetPlayer() {
  player = {
    x: 11 * TILE,
    y: 24 * TILE,
    size: 20,
    dir: DIR.up,
    directionName: "up",
    speed: 130,
    cooldown: 0,
    invulnerable: 2
  };
}

function spawnEnemy() {
  if (enemies.length >= 4 + Math.min(wave, 2)) return;
  const spawnPoints = [1, 12, 23];
  const cx = spawnPoints[Math.floor(Math.random() * spawnPoints.length)];
  const strong = wave > 1 && Math.random() < 0.25;
  enemies.push({
    x: cx * TILE + 2,
    y: 1 * TILE + 2,
    size: 20,
    dir: DIR.down,
    directionName: "down",
    speed: strong ? 62 : 78,
    cooldown: 0.5 + Math.random(),
    changeTimer: Math.random() * 2,
    hp: strong ? 2 : 1,
    strong
  });
}

function resetGame() {
  createMap();
  resetPlayer();
  enemies = [];
  bullets = [];
  particles = [];
  score = 0;
  lives = 3;
  wave = 1;
  baseDestroyed = false;
  gameState = "ready";
  enemySpawnTimer = 0;
  for (let i = 0; i < 3; i++) spawnEnemy();
}

function tileAtPixel(px, py) {
  const x = Math.floor(px / TILE);
  const y = Math.floor(py / TILE);
  if (x < 0 || y < 0 || x >= COLS || y >= ROWS) return STEEL;
  return map[y][x];
}

function solidAtRect(x, y, size) {
  const points = [
    [x + 1, y + 1],
    [x + size - 1, y + 1],
    [x + 1, y + size - 1],
    [x + size - 1, y + size - 1]
  ];
  return points.some(([px, py]) => {
    const tile = tileAtPixel(px, py);
    return tile === BRICK || tile === STEEL || tile === WATER;
  });
}

function moveTank(tank, dx, dy, dt) {
  const distance = tank.speed * dt;
  const nx = tank.x + dx * distance;
  const ny = tank.y + dy * distance;
  if (!solidAtRect(nx, tank.y, tank.size)) tank.x = nx;
  if (!solidAtRect(tank.x, ny, tank.size)) tank.y = ny;
  tank.x = Math.max(2, Math.min(COLS * TILE - tank.size - 2, tank.x));
  tank.y = Math.max(2, Math.min(ROWS * TILE - tank.size - 2, tank.y));
}

function setTankDirection(tank, directionName) {
  tank.directionName = directionName;
  tank.dir = DIR[directionName];
}

function shoot(tank, owner) {
  if (tank.cooldown > 0) return;
  const centerX = tank.x + tank.size / 2;
  const centerY = tank.y + tank.size / 2;
  bullets.push({
    x: centerX - 3 + tank.dir.x * 12,
    y: centerY - 3 + tank.dir.y * 12,
    dx: tank.dir.x,
    dy: tank.dir.y,
    owner,
    size: 6,
    speed: owner === "player" ? 260 : 175
  });
  tank.cooldown = owner === "player" ? 0.32 : 1.1 + Math.random();
}

function rectsOverlap(a, b) {
  return a.x < b.x + b.size &&
    a.x + a.size > b.x &&
    a.y < b.y + b.size &&
    a.y + a.size > b.y;
}

function bulletHitsTank(bullet, tank) {
  return bullet.x < tank.x + tank.size &&
    bullet.x + bullet.size > tank.x &&
    bullet.y < tank.y + tank.size &&
    bullet.y + bullet.size > tank.y;
}

function destroyTile(cx, cy) {
  if (cx < 0 || cy < 0 || cx >= COLS || cy >= ROWS) return;
  if (map[cy][cx] === BRICK) {
    map[cy][cx] = EMPTY;
    burst(cx * TILE + TILE / 2, cy * TILE + TILE / 2, "#c96a32", 5);
  }
}

function burst(x, y, color, count) {
  for (let i = 0; i < count; i++) {
    particles.push({
      x, y,
      dx: (Math.random() - 0.5) * 100,
      dy: (Math.random() - 0.5) * 100,
      life: 0.3 + Math.random() * 0.35,
      color
    });
  }
}

function updatePlayer(dt) {
  if (keys.ArrowUp || keys.KeyW) {
    setTankDirection(player, "up");
    moveTank(player, 0, -1, dt);
  } else if (keys.ArrowDown || keys.KeyS) {
    setTankDirection(player, "down");
    moveTank(player, 0, 1, dt);
  } else if (keys.ArrowLeft || keys.KeyA) {
    setTankDirection(player, "left");
    moveTank(player, -1, 0, dt);
  } else if (keys.ArrowRight || keys.KeyD) {
    setTankDirection(player, "right");
    moveTank(player, 1, 0, dt);
  }
  if (keys.Space) shoot(player, "player");
  player.cooldown = Math.max(0, player.cooldown - dt);
  player.invulnerable = Math.max(0, player.invulnerable - dt);
}

function updateEnemies(dt) {
  enemySpawnTimer -= dt;
  if (enemySpawnTimer <= 0 && enemies.length < 4) {
    spawnEnemy();
    enemySpawnTimer = 2.5;
  }

  for (const enemy of enemies) {
    enemy.cooldown -= dt;
    enemy.changeTimer -= dt;
    if (enemy.changeTimer <= 0) {
      const options = ["up", "down", "left", "right"];
      setTankDirection(enemy, options[Math.floor(Math.random() * options.length)]);
      enemy.changeTimer = 1 + Math.random() * 2;
    }

    moveTank(enemy, enemy.dir.x, enemy.dir.y, dt);
    if (enemy.cooldown <= 0 && Math.random() < 0.035) shoot(enemy, "enemy");

    if (enemy.cooldown <= 0) enemy.cooldown = 1.0;
  }
}

function updateBullets(dt) {
  for (let i = bullets.length - 1; i >= 0; i--) {
    const bullet = bullets[i];
    bullet.x += bullet.dx * bullet.speed * dt;
    bullet.y += bullet.dy * bullet.speed * dt;

    if (bullet.x < 0 || bullet.y < 0 ||
        bullet.x > canvas.width || bullet.y > canvas.height) {
      bullets.splice(i, 1);
      continue;
    }

    const cx = Math.floor((bullet.x + bullet.size / 2) / TILE);
    const cy = Math.floor((bullet.y + bullet.size / 2) / TILE);
    const tile = cx >= 0 && cy >= 0 && cx < COLS && cy < ROWS ? map[cy][cx] : STEEL;

    if (tile === STEEL) {
      bullets.splice(i, 1);
      burst(bullet.x, bullet.y, "#d6d6d6", 3);
      continue;
    }
    if (tile === BRICK) {
      bullets.splice(i, 1);
      destroyTile(cx, cy);
      continue;
    }

    if (cx === base.x && cy === base.y) {
      bullets.splice(i, 1);
      baseDestroyed = true;
      gameState = "gameover";
      burst((base.x + 0.5) * TILE, (base.y + 0.5) * TILE, "#ff6600", 20);
      continue;
    }

    if (bullet.owner === "player") {
      for (let e = enemies.length - 1; e >= 0; e--) {
        if (bulletHitsTank(bullet, enemies[e])) {
          enemies[e].hp--;
          bullets.splice(i, 1);
          burst(bullet.x, bullet.y, "#ffc400", 7);
          if (enemies[e].hp <= 0) {
            burst(enemies[e].x + 10, enemies[e].y + 10, "#ff8c00", 12);
            enemies.splice(e, 1);
            score += 100 + wave * 10;
          }
          break;
        }
      }
    } else if (player.invulnerable <= 0 && bulletHitsTank(bullet, player)) {
      bullets.splice(i, 1);
      lives--;
      burst(player.x + 10, player.y + 10, "#ff4040", 14);
      if (lives <= 0) {
        gameState = "gameover";
      } else {
        resetPlayer();
      }
    }
  }
}

function updateParticles(dt) {
  for (let i = particles.length - 1; i >= 0; i--) {
    const p = particles[i];
    p.x += p.dx * dt;
    p.y += p.dy * dt;
    p.life -= dt;
    if (p.life <= 0) particles.splice(i, 1);
  }
}

function update(dt) {
  if (gameState === "ready" || gameState === "gameover") return;
  updatePlayer(dt);
  updateEnemies(dt);
  updateBullets(dt);
  updateParticles(dt);

  if (enemies.length === 0 && bullets.every(b => b.owner !== "enemy")) {
    wave++;
    for (let i = 0; i < 3; i++) spawnEnemy();
  }
}

function drawTank(tank, isPlayer) {
  const x = tank.x;
  const y = tank.y;
  ctx.save();
  ctx.translate(x + tank.size / 2, y + tank.size / 2);
  let angle = 0;
  if (tank.directionName === "down") angle = Math.PI;
  if (tank.directionName === "left") angle = -Math.PI / 2;
  if (tank.directionName === "right") angle = Math.PI / 2;
  ctx.rotate(angle);

  ctx.fillStyle = isPlayer ? "#e5d000" : (tank.strong ? "#dd2a2a" : "#a8a8a8");
  ctx.fillRect(-9, -8, 18, 16);
  ctx.fillStyle = "#202020";
  ctx.fillRect(-10, -10, 5, 20);
  ctx.fillRect(5, -10, 5, 20);
  ctx.fillStyle = isPlayer ? "#fff36a" : "#e0e0e0";
  ctx.fillRect(-5, -5, 10, 10);
  ctx.fillStyle = "#202020";
  ctx.fillRect(-2, -10, 4, 12);
  ctx.restore();
}

function drawMap() {
  ctx.fillStyle = "#111";
  ctx.fillRect(0, 0, canvas.width, canvas.height);

  for (let y = 0; y < ROWS; y++) {
    for (let x = 0; x < COLS; x++) {
      const tile = map[y][x];
      const px = x * TILE;
      const py = y * TILE;
      if (tile === BRICK) {
        ctx.fillStyle = "#a94a24";
        ctx.fillRect(px, py, TILE, TILE);
        ctx.strokeStyle = "#d98a51";
        ctx.strokeRect(px + 2, py + 2, TILE - 4, 10);
      } else if (tile === STEEL) {
        ctx.fillStyle = "#69737a";
        ctx.fillRect(px, py, TILE, TILE);
        ctx.fillStyle = "#aab3b7";
        ctx.fillRect(px + 3, py + 3, TILE - 6, TILE - 6);
      } else if (tile === WATER) {
        ctx.fillStyle = "#166da1";
        ctx.fillRect(px, py, TILE, TILE);
        ctx.fillStyle = "#65b6d8";
        for (let i = 0; i < 3; i++) ctx.fillRect(px + i * 8, py + 5 + (i % 2) * 7, 5, 3);
      }
    }
  }

  // Base/eagle is drawn after terrain so it remains visible.
  ctx.fillStyle = baseDestroyed ? "#392020" : "#dedede";
  ctx.fillRect(base.x * TILE + 5, base.y * TILE + 5, 14, 14);
  ctx.fillStyle = baseDestroyed ? "#8a2020" : "#d4ae30";
  ctx.beginPath();
  ctx.moveTo(base.x * TILE + 12, base.y * TILE + 3);
  ctx.lineTo(base.x * TILE + 20, base.y * TILE + 19);
  ctx.lineTo(base.x * TILE + 4, base.y * TILE + 19);
  ctx.closePath();
  ctx.fill();

  // Bushes are drawn last as transparent cover.
  ctx.fillStyle = "rgba(45, 145, 55, 0.78)";
  for (let y = 0; y < ROWS; y++) {
    for (let x = 0; x < COLS; x++) {
      if (map[y][x] === BUSH) ctx.fillRect(x * TILE + 2, y * TILE + 2, TILE - 4, TILE - 4);
    }
  }
}

function drawHud() {
  ctx.fillStyle = "#f2f2f2";
  ctx.font = "14px Consolas";
  ctx.textAlign = "left";
  ctx.fillText(`SCORE ${score}`, 8, 17);
  ctx.textAlign = "right";
  ctx.fillText(`LIVES ${lives}  WAVE ${wave}`, canvas.width - 8, 17);
}

function draw() {
  drawMap();
  drawHud();

  if (player.invulnerable <= 0 || Math.floor(player.invulnerable * 8) % 2 === 0) {
    drawTank(player, true);
  }
  for (const enemy of enemies) drawTank(enemy, false);

  for (const bullet of bullets) {
    ctx.fillStyle = bullet.owner === "player" ? "#fff29a" : "#ff8a6a";
    ctx.fillRect(bullet.x, bullet.y, bullet.size, bullet.size);
  }
  for (const p of particles) {
    ctx.fillStyle = p.color;
    ctx.fillRect(p.x, p.y, 3, 3);
  }

  if (gameState === "ready") {
    ctx.fillStyle = "rgba(0, 0, 0, 0.72)";
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    ctx.fillStyle = "#ffd000";
    ctx.textAlign = "center";
    ctx.font = "28px Consolas";
    ctx.fillText("BATTLECITY", canvas.width / 2, 270);
    ctx.fillStyle = "#fff";
    ctx.font = "16px Consolas";
    ctx.fillText("WASD / СТРЕЛКИ — движение", canvas.width / 2, 320);
    ctx.fillText("SPACE — изстрел", canvas.width / 2, 345);
    ctx.fillText("НАТИСНИ ENTER", canvas.width / 2, 395);
  }

  if (gameState === "gameover") {
    ctx.fillStyle = "rgba(0, 0, 0, 0.78)";
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    ctx.fillStyle = baseDestroyed ? "#ff6040" : "#ffd000";
    ctx.textAlign = "center";
    ctx.font = "30px Consolas";
    ctx.fillText(baseDestroyed ? "БАЗАТА Е УНИЩОЖЕНА" : "GAME OVER", canvas.width / 2, 290);
    ctx.fillStyle = "#fff";
    ctx.font = "18px Consolas";
    ctx.fillText(`Резултат: ${score}`, canvas.width / 2, 330);
    ctx.fillText("ENTER — нова игра", canvas.width / 2, 365);
  }
}

function loop(timestamp) {
  const dt = Math.min((timestamp - lastTime) / 1000 || 0, 0.033);
  lastTime = timestamp;
  update(dt);
  draw();
  requestAnimationFrame(loop);
}

window.addEventListener("keydown", event => {
  if (["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Space"].includes(event.code)) {
    event.preventDefault();
  }
  keys[event.code] = true;

  if (event.code === "Enter") {
    if (gameState === "ready" || gameState === "gameover") resetGame();
    gameState = "playing";
  }
});

window.addEventListener("keyup", event => {
  keys[event.code] = false;
});

resetGame();
requestAnimationFrame(loop);