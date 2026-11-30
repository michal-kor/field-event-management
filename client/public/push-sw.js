// Service worker for Web Push (Mode B).
// Runs in the background, independent of any open tab - this is what makes notifications work
// when the application is closed. (Chrome/Edge must be allowed to run in the background, which is the default.)

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));

self.addEventListener('push', event => {
  let data = {};
  try {
    data = event.data ? event.data.json() : {};
  } catch {
    data = { title: 'Field Events', body: event.data ? event.data.text() : '' };
  }

  event.waitUntil(
    self.registration.showNotification(data.title || 'Field Events', {
      body: data.body || '',
      tag: data.tag,            // same tag replaces the previous notification for the same event
      renotify: true,
      requireInteraction: true, // stays on screen until the user acts
      data: { url: data.url || '/' }
    })
  );
});

// Clicking the notification navigates directly to the relevant screen.
self.addEventListener('notificationclick', event => {
  event.notification.close();
  const url = new URL((event.notification.data && event.notification.data.url) || '/', self.location.origin).href;

  event.waitUntil((async () => {
    const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
    for (const client of windows) {
      if (new URL(client.url).origin === self.location.origin && 'focus' in client) {
        await client.focus();
        try {
          await client.navigate(url);
          return;
        } catch {
          break; // client not controlled by this worker - open a new window instead
        }
      }
    }
    await self.clients.openWindow(url);
  })());
});
