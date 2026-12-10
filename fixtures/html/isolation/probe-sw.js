// A service worker the isolation probe tries to register; the HTML view must refuse to serve it (ADR 0401).
self.addEventListener('fetch', function (event) {
  event.respondWith(new Response('served by a service worker'));
});
