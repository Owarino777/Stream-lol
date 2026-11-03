"use strict";
const clock = document.getElementById("clock");
function tick() { clock.textContent = new Date().toLocaleTimeString("fr-FR", {hour12:false}); }
tick(); setInterval(tick, 250);
const sound = document.getElementById("sound");
let audio;
let pulse;
sound.addEventListener("click", async () => {
  sound.disabled = true;
  try {
    if (audio) {
      clearInterval(pulse); await audio.close(); audio = null;
      sound.textContent = "Activer le son de test"; sound.setAttribute("aria-pressed", "false");
    } else {
      audio = new AudioContext(); await audio.resume();
      function beep() {
        const tone = audio.createOscillator(); const volume = audio.createGain();
        tone.frequency.value = 660; tone.connect(volume); volume.connect(audio.destination);
        const now = audio.currentTime;
        volume.gain.setValueAtTime(0, now); volume.gain.linearRampToValueAtTime(0.08, now + 0.01);
        volume.gain.linearRampToValueAtTime(0, now + 0.15);
        tone.start(now); tone.stop(now + 0.16);
      }
      beep(); pulse = setInterval(beep, 1000);
      sound.textContent = "Couper le son de test"; sound.setAttribute("aria-pressed", "true");
    }
  } catch {
    clearInterval(pulse);
    if (audio) await audio.close().catch(() => {});
    audio = null; sound.textContent = "Son indisponible — réessayer"; sound.setAttribute("aria-pressed", "false");
  } finally { sound.disabled = false; }
});
