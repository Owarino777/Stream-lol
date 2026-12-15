using System.Text.Encodings.Web;

namespace LoLWatch.Web.Sessions;

internal static class SessionPage
{
    public static string Render(SessionRecord session) => $"""
        <!doctype html>
        <html lang="fr">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width,initial-scale=1">
          <meta name="robots" content="noindex,nofollow">
          <meta name="theme-color" content="#010a13">
          <title>Observation de {HtmlEncoder.Default.Encode(session.Player)} — LoL Watch</title>
          <link rel="icon" href="/icon.svg">
          <link rel="stylesheet" href="/style.css">
          <link rel="stylesheet" href="/session.css">
          <script src="/session-states.js" defer></script>
          <script src="/camera.js" defer></script>
          <script src="/session.js" defer></script>
        </head>
        <body>
          <header><a class="brand" href="/">LoL Watch</a></header>
          <main>
            <h1>{HtmlEncoder.Default.Encode(session.Player)}</h1>
            <p id="session-state" class="state" role="status" data-id="{session.Id}" data-state="{session.State}">Lecture de l’état…</p>
            <noscript>Activez JavaScript pour suivre l’état de la diffusion.</noscript>
            <section aria-labelledby="scan">
              <h2 id="scan">Scannez avec le téléphone (4G ou Wi-Fi)</h2>
              <div class="qr-frame">
                <img src="{session.QrUrl}" width="280" height="280" alt="QR code vers la vidéo de cette partie">
              </div>
              <div class="session-actions">
                <a href="/player.html?session={session.Id}" class="button">Ouvrir le lecteur</a>
                <a href="{HtmlEncoder.Default.Encode(session.ReadUrl)}" class="button secondary">Vidéo directe</a>
              </div>
            </section>
            <p class="help">Toute personne disposant du lien peut suivre la partie et piloter la caméra pendant la diffusion.</p>
            <section id="camera" class="camera" aria-labelledby="camera-title" hidden>
              <h2 id="camera-title">Caméra</h2>
            </section>
          </main>
        </body>
        </html>
        """;
}
