# Glass: passkey preview

- Existing account: sign in with the account password, open account settings, and choose **Добавить ключ доступа** within five minutes. Confirm in Windows Hello or a compatible security key.
- Later, choose **Войти по ключу доступа**. A dedicated WebView2 window opens only the application’s official HTTPS account page. The native session is exchanged separately from the page.
- A passkey signs into the account; it does not unlock encrypted sync. Use the existing sync phrase on a new device. Password-based registration and account recovery policy are unchanged. Sign-in remains in memory until the existing vault is unlocked.
- Roll out the new Host67 service before the new client and make sure GLASS_ORIGIN is exactly the official HTTPS origin. A different domain is not a drop-in replacement for the existing RP ID. Do not permit a public copy of the account page to accept login grants by URL.
- Release gates: test Windows Hello and a security key on actual Windows/WebView2; test account reauthentication, cancellation, and fallback; test production PostgreSQL migration on a private staging copy; confirm key removal/recovery UX before general rollout.
- The one-time legacy account-reset script must not be used after passkeys are deployed without updating the table scope. Passkeys remain bound to the original account incarnation; a newly registered account cannot use the old account’s key.
