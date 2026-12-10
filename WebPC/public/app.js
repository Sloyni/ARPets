const get = id => document.getElementById(id);
const form = get('pair-form');
const controls = get('controls');
const video = get('input');
const canvas = get('encoder');
const context = canvas.getContext('2d', { alpha: false });
const image = get('rendered');
const status = get('status');
const connection = get('link-status');
const breedMenu = get('breed');
const coatMenu = get('coat');
const SpeechRecognition = window.SpeechRecognition || window.webkitSpeechRecognition;
const client = crypto.randomUUID();
const labels = {
  Ready: 'Vise le sol et place le chien.', Idle: 'Il est attentif.', LieDown: 'Il s’allonge.',
  Sleep: 'Il dort.', Wake: 'Il se réveille.', Follow: 'Il vient vers toi.',
  ChaseBall: 'Il court chercher la balle.', BringBall: 'Il rapporte la balle.'
};

let breeds = [];
let ready = false;
let source = '';
let stream;
let request;
let generation = 0;
let actionId = 0;
let pending;
let placed = false;
let fetching = false;
let objectUrl;
let motion = false;
let baseline;
let yaw = 0;
let pitch = 31;
let notice = '';
let noticeUntil = 0;
let catalogTimer;
let recognition;

function say(message, duration = 3500) {
  notice = message;
  noticeUntil = performance.now() + duration;
  status.textContent = message;
}

function updateButtons() {
  const active = !!source && ready;
  get('place').disabled = !active || placed || !!pending;
  get('fetch').disabled = !active || !placed || fetching || !!pending;
  get('speak').disabled = !active || !placed || fetching || !!pending;
  breedMenu.disabled = !ready;
  for (const button of document.querySelectorAll('[data-action]')) {
    button.disabled = !active || !placed || !!pending;
  }
  get('reticle').hidden = !active || placed || image.hidden;
  get('stop').hidden = !source;
  get('motion').hidden = source !== 'camera' || !('DeviceOrientationEvent' in window) || motion;
}

function changeCoats() {
  const names = breeds[Number(breedMenu.value)]?.coats ?? [];
  coatMenu.replaceChildren(...names.map((name, index) => new Option(name, index)));
  get('coat-label').hidden = names.length <= 1;
}
breedMenu.addEventListener('change', changeCoats);

async function refreshCatalog() {
  try {
    const response = await fetch('/api/catalog', { cache: 'no-store' });
    if (response.status === 401) {
      clearTimeout(catalogTimer);
      stop();
      form.hidden = false;
      controls.hidden = true;
      connection.textContent = 'Code requis';
      return;
    }
    if (!response.ok) throw Error();
    form.hidden = true;
    controls.hidden = false;
    const data = await response.json();
    ready = data.ready;
    connection.textContent = ready ? 'Unity connecté' : 'Unity démarre…';
    if (!breeds.length && data.breeds.length) {
      breeds = data.breeds;
      breedMenu.replaceChildren(...breeds.map((breed, index) => new Option(breed.label, index)));
      changeCoats();
    }
    if (!source && performance.now() >= noticeUntil)
      status.textContent = ready ? 'Ouvre la caméra ou essaie la pièce virtuelle.' : 'Le PC prépare le rendu.';
    updateButtons();
  } catch {
    ready = false;
    connection.textContent = 'PC indisponible';
    updateButtons();
  }
  catalogTimer = setTimeout(refreshCatalog, 2000);
}

form.addEventListener('submit', async event => {
  event.preventDefault();
  const button = form.querySelector('button');
  button.disabled = true;
  try {
    const response = await fetch('/api/pair', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ pin: get('pin').value.trim() })
    });
    const result = await response.json();
    if (!response.ok) throw Error(result.error);
    get('pin').value = '';
    get('pair-message').textContent = '';
    clearTimeout(catalogTimer);
    await refreshCatalog();
  } catch (error) {
    get('pair-message').textContent = error.message;
  } finally {
    button.disabled = false;
  }
});

function queue(action, x = .5, y = .62) {
  if (!source || !ready || pending) return;
  pending = { action, x, y, actionId: ++actionId };
  updateButtons();
}
get('place').addEventListener('click', () => queue('place'));
get('fetch').addEventListener('click', () => queue('fetch'));
for (const button of document.querySelectorAll('[data-action]'))
  button.addEventListener('click', () => queue(button.dataset.action));
image.addEventListener('click', event => {
  if (placed) return;
  const rect = image.getBoundingClientRect();
  queue('place', (event.clientX - rect.left) / rect.width, (event.clientY - rect.top) / rect.height);
});

function onOrientation(event) {
  if (typeof event.alpha !== 'number' || typeof event.beta !== 'number') return;
  if (Math.abs(window.orientation || 0) === 90) return;
  baseline ??= event.alpha;
  yaw = ((baseline - event.alpha + 540) % 360) - 180;
  pitch = Math.max(9, Math.min(72, 90 - event.beta));
}
get('motion').addEventListener('click', async () => {
  try {
    if (typeof DeviceOrientationEvent.requestPermission === 'function' &&
        await DeviceOrientationEvent.requestPermission() !== 'granted') {
      say('Les mouvements du téléphone restent désactivés.');
      return;
    }
    motion = true;
    window.addEventListener('deviceorientation', onOrientation);
    updateButtons();
    say('Oriente ton téléphone vers le sol.');
  } catch {
    say('Les mouvements du téléphone ne sont pas accessibles.');
  }
});

get('speak').hidden = !SpeechRecognition;
get('speak').addEventListener('click', () => {
  if (recognition) return;
  recognition = new SpeechRecognition();
  recognition.lang = 'fr-FR';
  recognition.onresult = event => {
    const heard = event.results[0][0].transcript.toLowerCase().normalize('NFD').replace(/\p{M}/gu, '');
    if (/\b(ramene|rapporte|va chercher)(?:[- ]moi)? la balle\b/.test(heard)) queue('fetch');
    else say('Dis « Ramène la balle » ou touche Lancer la balle.');
  };
  recognition.onerror = () => say('La voix est indisponible. Touche Lancer la balle.');
  recognition.onend = () => { recognition = null; };
  try {
    recognition.start();
    say('Dis « Ramène la balle ».');
  } catch {
    recognition = null;
    say('La voix est indisponible. Touche Lancer la balle.');
  }
});

function stop() {
  generation++;
  request?.abort();
  recognition?.abort();
  recognition = null;
  stream?.getTracks().forEach(track => track.stop());
  stream = null;
  video.srcObject = null;
  window.removeEventListener('deviceorientation', onOrientation);
  motion = false;
  baseline = undefined;
  pending = null;
  source = '';
  if (objectUrl) URL.revokeObjectURL(objectUrl);
  objectUrl = undefined;
  image.removeAttribute('src');
  image.hidden = true;
  get('empty').hidden = false;
  get('mode').hidden = true;
  updateButtons();
}
get('stop').addEventListener('click', () => {
  stop();
  say('Caméra et diffusion arrêtées.');
});
window.addEventListener('pagehide', stop);
document.addEventListener('visibilitychange', () => { if (document.hidden && source) stop(); });

get('camera').addEventListener('click', async () => {
  stop();
  const epoch = generation;
  if (!navigator.mediaDevices?.getUserMedia) {
    say('Ouvre la page HTTPS après avoir installé le certificat local sur ton iPhone.');
    return;
  }
  const cameraButton = get('camera');
  cameraButton.disabled = true;
  try {
    const openedStream = await navigator.mediaDevices.getUserMedia({
      video: { facingMode: { ideal: 'environment' }, width: { ideal: 640 }, height: { ideal: 960 }, frameRate: { ideal: 20, max: 24 } },
      audio: false
    });
    if (epoch !== generation) {
      openedStream.getTracks().forEach(track => track.stop());
      return;
    }
    stream = openedStream;
    video.srcObject = stream;
    await video.play();
    if (epoch !== generation) return;
    start('camera');
  } catch (error) {
    if (epoch === generation) {
      stop();
      say(error.name === 'NotAllowedError' ? 'Autorise la caméra dans les réglages de Safari.' : 'La caméra est indisponible sur cet appareil.');
    }
  } finally {
    cameraButton.disabled = false;
  }
});
get('simulate').addEventListener('click', () => {
  stop();
  start('demo');
});

function start(mode) {
  source = mode;
  noticeUntil = 0;
  get('mode').textContent = mode === 'camera' ? 'Caméra · rendu PC' : 'Pièce virtuelle';
  get('mode').hidden = false;
  updateButtons();
  void pump(generation);
}

function captureCamera() {
  if (video.readyState < 2 || !video.videoWidth) return Promise.resolve(null);
  const ratio = canvas.width / canvas.height;
  const width = Math.min(video.videoWidth, video.videoHeight * ratio);
  const height = width / ratio;
  context.drawImage(video, (video.videoWidth - width) / 2, (video.videoHeight - height) / 2,
    width, height, 0, 0, canvas.width, canvas.height);
  return new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg', .69));
}

async function pump(epoch) {
  if (epoch !== generation || !source) return;
  const time = performance.now();
  let retry = 0;
  try {
    const data = source === 'camera' ? await captureCamera() : '';
    if (epoch !== generation) return;
    if (data !== null) {
      const currentRequest = new AbortController();
      request = currentRequest;
      const response = await fetch('/api/frame', {
        method: 'POST', signal: currentRequest.signal, body: data,
        headers: {
          'Content-Type': 'image/jpeg',
          'x-frame-meta': JSON.stringify({ client, ...pending, breed: Number(breedMenu.value),
            coat: Number(coatMenu.value), motion: motion && baseline !== undefined, yaw, pitch })
        }
      });
      if (!response.ok) {
        retry = response.status === 409 ? 650 : 1100;
        throw Error((await response.json()).error);
      }
      const meta = JSON.parse(response.headers.get('x-frame-meta'));
      const frame = await response.blob();
      if (epoch !== generation) return;
      const url = URL.createObjectURL(frame);
      image.src = url;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
      objectUrl = url;
      get('empty').hidden = true;
      image.hidden = false;
      placed = meta.placed;
      fetching = ['ChaseBall', 'BringBall'].includes(meta.state);
      if (pending && pending.actionId <= meta.actionId) pending = null;
      if (meta.notice === 'aim') say('Vise une zone plus basse pour placer le chien.');
      if (performance.now() >= noticeUntil)
        status.textContent = labels[meta.state] || labels.Ready;
      updateButtons();
    }
  } catch (error) {
    if (epoch !== generation) return;
    status.textContent = error.message === 'Failed to fetch' ? 'Connexion au PC interrompue…' : error.message;
    retry ||= 900;
  }
  setTimeout(() => pump(epoch), Math.max(retry, 110 - (performance.now() - time), 5));
}

void refreshCatalog();
