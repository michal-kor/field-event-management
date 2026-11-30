# מסמך ארכיטקטורה – Field Event Management System

> **מבנה המסמך:** סעיפים 1 עד 8 תואמים אחד לאחד לרשימת התכנים שנדרשה בסעיף 7.א במבחן. תשובות לשאר הסעיפים במבחן (משתמשי המערכת, תקשורת בזמן אמת) נמצאות בתוך הסעיף המתאים, ושאלת הבונוס ופירוט השימוש ב-AI מופיעים כנספחים.

| # | הנדרש בסעיף 7.א במבחן | סעיף במסמך |
|---|---|---|
| 1 | תרשים ארכיטקטורה של כלל המערכת | 1 |
| 2 | תיאור כל רכיב ותפקידו | 2 |
| 3 | תיאור מפורט של ה-Agent | 3 |
| 4 | State Machine – מצבים ותרשים מעברים | 4 |
| 5 | מודל נתונים | 5 |
| 6 | מנגנון אבטחה ואימות | 6 |
| 7 | התנהגות כשאחד הרכיבים אינו זמין | 7 |
| 8 | trade-offs ובחירות טכנולוגיות מנומקות | 8 |

| נושא נוסף מהמבחן | איפה |
|---|---|
| משתמשי המערכת (סעיף 3 במבחן) | 2.4 |
| תקשורת בזמן אמת – שני מצבי התראה (סעיף 4 במבחן) | 2.5 |
| שאלת בונוס – Offline | נספח א |
| מה ממומש ומה Skeleton | נספח ב |
| שימוש בכלי AI ומקורות עזר | נספח ג |

---

## תקציר

המערכת בנויה משלושה רכיבים נפרדים. **Agent** קולט אירועים ממקורות חיצוניים, מאמת כל מקור בחתימה דיגיטלית (HMAC), ושומר כל אירוע על דיסק לפני שהוא מעביר אותו לשרת. כך אירוע לא אובד גם כשהשרת לא זמין, וזה נבדק בפועל. **השרת המרכזי** (.NET 10) מנהל לכל אירוע מחזור חיים קבוע (State Machine) שאי אפשר לעקוף, אוכף הרשאות בין סדרן לטכנאי, ושומר את כל ההיסטוריה ב-SQL Server. **ממשק המשתמש** (Angular 21) מתעדכן בזמן אמת דרך SignalR כשהמשתמש מחובר, ומקבל התראת Push כשהדפדפן סגור.

העיקרון המנחה הוא פשטות עם אמינות: תקשורת HTTPS רגילה ותור מקומי ב-Agent במקום Message Broker, וכל רכיב מאחורי Interface, כך שאפשר להרחיב או להחליף אותו בלי לשנות את השאר. ה-Flow הנדרש ממומש מקצה לקצה ונבדק, ושאר המערכת בנויה כ-Skeleton מסודר.

---

## 1. תרשים ארכיטקטורה של כלל המערכת

```mermaid
flowchart LR
    subgraph Sources["External sources"]
        S1["Sensors"]
        S2["External systems (ERP...)"]
        S3["Manual reports portal"]
    end

    subgraph Agent["Agent (Windows Service, .NET)"]
        WH["HTTPS Webhook<br/>POST /ingest/{sourceId}"]
        AD["Pull adapters<br/>(MQTT / polling) - skeleton"]
        AUTH["HMAC source<br/>authenticator"]
        NORM["Normalizers<br/>(per source type)"]
        OB[("Outbox<br/>SQLite")]
        FWD["Forwarder<br/>retry + backoff"]
    end

    subgraph Server["Central server (ASP.NET Core)"]
        ING["Ingest API<br/>(Agent API key)"]
        APP["Application layer<br/>use cases + State Machine"]
        NOTIF["Notification service<br/>(mode A / mode B)"]
        HUB["SignalR Hub<br/>+ Presence"]
        PUSH["Web Push sender<br/>(VAPID)"]
        REST["REST API<br/>(JWT + roles)"]
    end

    DB[("SQL Server")]
    PS["Browser push service<br/>(FCM / Mozilla / WNS)"]

    subgraph Client["Angular client"]
        UI["Dispatcher UI / Technician UI"]
        SW["Service Worker"]
    end

    S1 & S2 & S3 -- "HTTPS + HMAC" --> WH
    AD -.-> NORM
    WH --> AUTH --> NORM --> OB --> FWD
    FWD -- "HTTPS + X-Agent-Key<br/>idempotent EventId" --> ING
    ING --> APP --> DB
    REST --> APP
    APP --> NOTIF
    NOTIF -- "online" --> HUB
    NOTIF -- "offline" --> PUSH --> PS --> SW
    HUB <-- "WSS (JWT)" --> UI
    UI -- "HTTPS (JWT)" --> REST
```

### 1.1 תקציר ההחלטות המרכזיות

| נושא | ההחלטה | הנימוק בקצרה |
|---|---|---|
| שפה וסביבה | **.NET 10 (LTS)** לשרת ול-Agent, **Angular 21**, **SQL Server** | שפה אחת ו-Contract משותף בין ה-Agent לשרת; SignalR הוא פתרון real-time מובנה ב-ASP.NET Core |
| מימוש ה-Agent | **שירות עצמאי (.NET Generic Host)** עם Webhook מעל HTTPS, ו-Adapters למקורות שנמשכים (pull) | רץ ברציפות, מותקן כ-Windows Service, ונחשף למקורות בלי תלות בזמינות השרת |
| אמינות ה-Agent | **Outbox מקומי ב-SQLite** (store-and-forward) | האירוע נשמר בדיסק לפני שמחזירים אישור למקור, ולכן לא אובד גם כשהשרת למטה |
| Agent ← שרת | **HTTPS POST** עם API Key, ו-**Idempotency Key** (EventId) | פשוט, עובר כל Firewall, והאמינות כבר מגיעה מה-Outbox. אין צורך ב-Broker |
| אימות מקורות | **HMAC-SHA256 לכל מקור** + Timestamp | אימות מקור + שלמות תוכן + הגנה מ-Replay. הסוד עצמו לא עובר ברשת |
| State Machine | **טבלת מעברים מפורשת בקוד ה-Domain**, כולל הרשאה לפי תפקיד | כל מה שלא מופיע בטבלה אסור. קל לקרוא ב-Review ולבדוק ב-Unit Tests |
| זמן אמת (מחובר) | **SignalR** (WebSocket עם fallback) | חיבור דו-כיווני, Reconnect אוטומטי, Groups ו-Users מובנים |
| התראה (לא מחובר) | **Web Push (VAPID) + Service Worker** | הסטנדרט היחיד שמציג התראה כשהדפדפן סגור, בלי אפליקציה נייטיבית |
| איך יודעים מצב משתמש | **Presence לפי חיבורי SignalR פתוחים** בשרת | השרת קובע לפי עובדה (יש חיבור או אין), לא לפי דגל שהלקוח מדווח |
| אימות משתמשים | **JWT Bearer** עם Policies לפי תפקיד, ואכיפה בשרת | Stateless, עובד עם REST ועם SignalR. ב-Production מחליפים ב-OIDC מול IdP ארגוני |

---

## 2. תיאור כל רכיב ותפקידו

**עקרון מנחה:** כל רכיב עושה דבר אחד, ויש לו גבול ברור:

* **ה-Agent** יודע לקבל אירועים, לאמת את המקור, לנרמל ולוודא שהאירוע יגיע לשרת. הוא **לא** מכיר משתמשים, סטטוסים או התראות.
* **השרת** אחראי על הלוגיקה העסקית, ההרשאות, ה-State Machine, השמירה וההתראות. הוא **לא** מכיר פורמטים של מקורות, וכל אירוע מגיע אליו בפורמט קנוני אחד.
* **הלקוח** אחראי על התצוגה בלבד. כל הרשאה נאכפת בשרת.

### 2.1 מבנה הקוד

```
src/
  FieldEvents.Contracts      ← החוזה בין ה-Agent לשרת (IngestEventRequest). בלי תלויות.
  FieldEvents.Domain         ← ישויות, State Machine וחוקים עסקיים. בלי תלות ב-DB או ב-Framework.
  FieldEvents.Application    ← Use cases + Ports (interfaces): repositories, notifiers, presence.
  FieldEvents.Infrastructure ← Adapters: EF Core/SQL Server, Web Push, PBKDF2, Presence.
  FieldEvents.Api            ← Composition root: Controllers, SignalR Hub, Auth, Error handling.
  FieldEvents.Agent          ← השירות העצמאי.
tests/
  FieldEvents.Domain.Tests       ← State Machine וה-Aggregate
  FieldEvents.Application.Tests  ← Ingestion (Idempotency) ובחירת מצב התראה
  FieldEvents.Agent.Tests        ← HMAC ו-Normalizers
client/                          ← Angular
```

**כיוון התלויות:** `Api → Infrastructure → Application → Domain`. ה-Domain לא תלוי באף שכבה.

**למה Clean/Layered ולא פרויקט אחד?** החלק הקריטי במערכת (State Machine, Idempotency ובחירת ערוץ ההתראה) צריך להיות **בדיק בלי DB ובלי SignalR**. הבדיקות ב-`Application.Tests` רצות עם Fakes פשוטים, וזה אפשרי רק בגלל ה-Ports.
**ה-trade-off:** יותר פרויקטים וקבצים. כדי שזה לא יגלוש ל-Over-engineering, לא הוספתי CQRS, MediatR או AutoMapper. ה-Services פשוטים, וה-Mapping כתוב ידנית ומפורש.

### 2.2 Agent מרכזי – מאזין לאירועים

רכיב שירות עצמאי שרץ ברציפות, קולט אירועים ממקורות שונים, מאמת אותם ומעביר לשרת המרכזי בלי לאבד אף אירוע. התיאור המפורט בסעיף 3.

### 2.3 שרת מרכזי (Backend)

מקבל אירועים מה-Agent, מנהל את הלוגיקה העסקית ומתקשר עם הלקוחות. בנוי בשכבות (מבנה הקוד מופיע בסעיף 2.1).

**כל אחריות שנדרשה מהשרת, לפי סדר הדרישות במבחן, ואיפה היא ממומשת:**

| דרישה | איפה |
|---|---|
| קבלת אירועים מה-Agent בזמן אמת | `IngestController` → `EventIngestionService` |
| State Machine לכל אירוע | `Domain/EventStateMachine` + `FieldEvent.ChangeStatus/AssignTo` |
| הרשאות והפרדה בין משתמשים | Policies ב-`Program.cs`, סינון ב-`EventQueryService`, אכיפה ב-Domain |
| התראה לטכנאי בלי קשר למצב חיבורו | `NotificationService.NotifyAssignmentChangedAsync` (SignalR או Push) |
| רשימת טכנאים וסטטוס חיבור בזמן אמת | `EventsHub` + `IPresenceTracker` + `GET /api/technicians` |
| רשימת אירועים לכל טכנאי | `ListActiveByTechnicianAsync` |
| העברה מטכנאי לטכנאי, שני הצדדים מתעדכנים | `FieldEvent.AssignTo` (Transfer) + `EventAssigned` / `EventUnassigned` |
| שמירת נתונים והיסטוריה | `EventStatusHistory` + `EventAssignments` |

### 2.4 משתמשי המערכת

#### סדרן / מנהל

| יכולת (לפי סדר המבחן) | איך זה עובד | סטטוס |
|---|---|---|
| רואה את כל האירועים הפעילים | `GET /api/events` מחזיר לסדרן את כל האירועים שאינם סגורים או מבוטלים | ✅ |
| התראה מיידית על כל אירוע חדש, גם כשהדפדפן סגור | מחובר: SignalR לקבוצת הסדרנים. לא מחובר: Web Push (סעיף 2.5) | ✅ |
| מקצה אירועים לטכנאים | `POST /api/events/{id}/assign` | ✅ |
| מקצה לכל טכנאי בלי קשר למצב חיבורו | ההקצאה לא בודקת חיבור. רק ערוץ ההתראה לטכנאי נקבע לפי מצבו | ✅ |
| לוח מחוונים עם סטטוס הטכנאים ורשימת האירועים שלהם | `GET /api/technicians` + עדכון `TechnicianPresenceChanged` בזמן אמת | ✅ |
| מעביר אירוע מטכנאי לטכנאי, ושני הצדדים מתעדכנים | אותו Endpoint של הקצאה. החדש מקבל `EventAssigned`, הקודם `EventUnassigned` | ✅ |
| סוגר אירוע או מסמן עדיפות | סגירה וביטול דרך `POST /api/events/{id}/status` לפי ה-State Machine. שינוי עדיפות: Endpoint קיים | ✅ סגירה / 🟡 עדיפות |
| מקבל התראה כשטכנאי שולח עדכון | עדכון סטטוס של טכנאי שולח `EventUpdated` לסדרנים. הערות טכנאי: Skeleton | ✅ / 🟡 |

#### טכנאי / מפעיל שטח

| יכולת (לפי סדר המבחן) | איך זה עובד | סטטוס |
|---|---|---|
| רואה רק אירועים שמוקצים לו | השרת מסנן ב-`EventQueryService`. ניסיון לפתוח אירוע של אחר מחזיר `403` | ✅ |
| התראה מיידית כשאירוע מוקצה לו, גם כשהדפדפן סגור | מחובר: `EventAssigned` ב-SignalR. לא מחובר: Web Push | ✅ |
| מעדכן סטטוס בין מצבים מוגדרים | כפתורים לפי `availableStatusChanges` מהשרת. השרת אוכף את ה-State Machine | ✅ |
| שולח בקשה לקבל אירוע פנוי | `POST /api/events/{id}/claim` וטבלת `ClaimRequests` | 🟡 Skeleton |
| שולח הערה או עדכון לסדרן | `POST /api/events/{id}/comments` וטבלת `EventComments` | 🟡 Skeleton |

### 2.5 ממשק משתמש (Frontend – Angular) ותקשורת בזמן אמת

* **ממשק נפרד לכל סוג משתמש:** אזור `/dispatcher` לסדרן ואזור `/technician` לטכנאי, כל אחד עם Route Guard לפי תפקיד. ה-Guards הם UX בלבד, וההרשאות נאכפות בשרת (סעיף 6).
* **עדכונים בזמן אמת:** חיבור SignalR אחד לכל לשונית, ו-Service Worker להתראות כשהדפדפן סגור (סעיפים 2.5.1–2.5.4).

* **Zoneless** (ברירת המחדל ב-Angular 21, בלי zone.js): כל ה-State של המסכים מוחזק ב-**Signals**. הודעת SignalR, תשובת HTTP או טיימר מעדכנים Signal, וזה מה שמפעיל רינדור. אין "קסם" של zone.js שמזהה שינויים, ולכן הזרימה צפויה, החבילה קטנה יותר והביצועים טובים יותר.
* **מבנה:** Standalone components, `inject()`, Control flow (`@if` / `@for`), `input()` שמחובר לפרמטרים של ה-Route (`withComponentInputBinding`), ו-`takeUntilDestroyed` לניהול Subscriptions.
* **Signal Forms לא נבחרו בכוונה:** ב-Angular 21 הם עדיין Experimental, ומבחן שאמור להיות יציב לא צריך להישען על API שעשוי להשתנות. הטופס היחיד (Login) משתמש ב-`ngModel` שמחובר ל-Signals, והמעבר ל-Signal Forms יהיה פשוט כשהם ייצאו כיציבים.
* **בדיקות:** Vitest, ה-Runner שהוא ברירת המחדל ב-Angular 21. הלוגיקה של עדכון הרשימה בזמן אמת הוצאה לפונקציה טהורה (`applyEventUpdate`) ונבדקת בלי רינדור.
* **Build:** `@angular/build` (esbuild + Vite). Dev server עם Proxy ל-API ול-WebSocket, כך שהכול רץ מאותו Origin ואין צורך ב-CORS.

#### 2.5.1 שני מצבי התראה, שני ערוצים נפרדים

| | מצב א' – מחובר | מצב ב' – לא מחובר |
|---|---|---|
| מתי | יש לפחות לשונית אחת פתוחה עם חיבור SignalR פעיל | אין אף חיבור פתוח, הדפדפן או האפליקציה סגורים |
| ערוץ | **SignalR** (WebSocket, עם fallback ל-SSE ו-Long Polling) | **Web Push** (RFC 8030 + VAPID) דרך שירות ה-Push של הדפדפן |
| מה המשתמש רואה | עדכון מיידי של הטבלה + Toast, בלי רענון | התראת מערכת הפעלה. לחיצה עליה פותחת את המסך הרלוונטי (`/dispatcher/events/{id}`) |
| מי מציג | קומפוננטות Angular | Service Worker (`push-sw.js`), שרץ גם כשאין לשונית פתוחה |
| תוכן | ה-DTO המלא | כותרת קצרה + URL. התוכן מוצפן מקצה לקצה (RFC 8291) ושירות ה-Push לא יכול לקרוא אותו |

**ההפרדה:** ה-Application מגדיר שני Ports, `IRealtimeNotifier` (מצב א') ו-`IPushNotifier` (מצב ב'). **רק `NotificationService` יודע על שני המצבים ומחליט ביניהם.** שאר הקוד קורא לפעולה עסקית כמו `NotifyNewEventAsync`, ולא יודע איזה ערוץ ישמש.

#### 2.5.2 כיצד השרת יודע באיזה מצב נמצא כל משתמש

**לפי עובדה ולא לפי דיווח:** משתמש נחשב "מחובר" כל עוד יש לו **לפחות חיבור SignalR פתוח אחד** לשרת.

* `OnConnectedAsync` ו-`OnDisconnectedAsync` של ה-Hub מעדכנים את `IPresenceTracker`, שסופר חיבורים לכל משתמש. כך שתי לשוניות או שני מכשירים נספרים נכון: המשתמש מנותק רק כשהחיבור **האחרון** נסגר.
* דפדפן שקרס או רשת שנפלה: SignalR מזהה שה-Keep-alive נעלם (Timeout של כ-30 שניות) וקורא ל-`OnDisconnectedAsync`.
* אותו מנגנון מזין את **לוח המחוונים של הסדרן**: חיבור או ניתוק של טכנאי משדר `TechnicianPresenceChanged` לקבוצת הסדרנים.

#### 2.5.3 כיצד מתנהל המעבר בין שני מצבי ההתראה

```mermaid
flowchart TD
    E["Business event<br/>(new event / assignment / update)"] --> N["NotificationService"]
    N --> Q{"presence.IsOnline(user)?"}
    Q -- yes --> A["SignalR: Clients.User / Group<br/>(mode A)"]
    Q -- no --> B["Load user's push subscriptions<br/>send Web Push (mode B)"]
    A --> T{"tab hidden?"}
    T -- yes --> L["client shows OS notification<br/>via service worker"]
    T -- no --> U["in-app update + toast"]
    B --> SW["Service worker shows notification<br/>click -> deep link"]
```

* **ההחלטה מתקבלת לכל משתמש ולכל הודעה, ברגע השליחה.** אין "מצב" שנשמר ויכול להתיישן.
* **אירוע חדש לסדרנים:** Broadcast אחד לקבוצה `role:Dispatcher` (כל המחוברים), ו-Push רק לסדרנים שאינם מחוברים.
* **הקצאה לטכנאי:** אם מחובר, `EventAssigned` דרך SignalR. אם לא, Push. ההקצאה עצמה **לא תלויה** במצב החיבור.
* **העברה:** הטכנאי החדש מקבל `EventAssigned` והקודם מקבל `EventUnassigned`, כל אחד בערוץ שמתאים למצבו.
* **מצב ביניים, לשונית ברקע:** המשתמש מחובר אבל לא מסתכל. הלקוח מקבל את ההודעה ב-SignalR, ואם `document.hidden`, מציג התראת מערכת דרך ה-Service Worker. כך גם משתמש "מחובר" לא מפספס.
* **ההתראות הן Best-effort, האמת נמצאת ב-DB:** הודעה שאבדה לא מאבדת אירוע. בכל Reconnect (`onreconnected`) ובכל טעינת מסך, הלקוח טוען מחדש מה-API. Race (משתמש התנתק בדיוק בין הבדיקה לשליחה) נסגר בטעינה הזו.

#### 2.5.4 כיצד נשמר ה-Subscription של כל משתמש

1. אחרי התחברות המשתמש לוחץ "Enable notifications". הדפדפן מבקש הרשאה ורושם את ה-Service Worker.
2. הלקוח מבקש מהשרת את ה-**VAPID Public Key** ויוצר `pushManager.subscribe(...)`.
3. הלקוח שולח `{ endpoint, keys: { p256dh, auth } }` ל-`POST /api/push/subscriptions`.
4. השרת שומר בטבלה `PushSubscriptions`, **שורה לכל דפדפן או מכשיר**, משויכת ל-`UserId` מה-JWT (לא מגוף הבקשה).
5. **Upsert לפי Endpoint:** אם משתמש אחר מתחבר מאותו דפדפן, ה-Subscription עובר אליו (`Rebind`). ב-Logout הלקוח מוחק את השיוך.
6. בכל התחברות, אם ההרשאה כבר ניתנה, ה-Subscription נשלח שוב באופן שקט (רענון).
7. **ניקוי:** שירות ה-Push מחזיר `404/410` ל-Subscription שבוטל, והשרת מוחק אותו.

#### 2.5.5 למה SignalR ולמה Web Push

| חלופה (מצב א') | למה לא |
|---|---|
| WebSocket "נקי" | צריך לבנות בעצמנו Reconnect, Heartbeat, Groups, Fallback ו-Auth. SignalR נותן את כל זה מובנה ב-ASP.NET Core |
| Server-Sent Events | חד-כיווני ונוח, אבל אין Groups או Users מובנים, ויש מגבלת חיבורים ב-HTTP/1.1 |
| Polling | השהיה, עומס מיותר, ולא באמת "זמן אמת" |

| חלופה (מצב ב') | למה לא |
|---|---|
| FCM / APNs ישירות | דורש אפליקציה נייטיבית או SDK של ספק. Web Push הוא סטנדרט W3C שעובד ב-Chrome, Edge, Firefox ו-Safari |
| Email / SMS | השהיה ועלות, וזה לא "התראה מיידית". מתאים כ-**Escalation** אם התראה לא נקראה (מחוץ ל-Scope) |

**מגבלה שחשוב להכיר:** "דפדפן סגור לחלוטין" עובד כשתהליך הרקע של הדפדפן ממשיך לרוץ. זו ברירת המחדל ב-Chrome וב-Edge על Windows ("Continue running background apps"). אם המשתמש כיבה את האפשרות הזו, ההתראות יגיעו כשהדפדפן ייפתח. לצוותי שטח עם דרישת זמינות קשיחה, הפתרון הוא PWA מותקנת או אפליקציה נייטיבית, ואותו `IPushNotifier` יכול לקבל מימוש נוסף (FCM).

#### 2.5.6 Scale-out

ה-Presence וה-Groups של SignalR נשמרים בזיכרון של מופע השרת. במופע אחד זה מספיק. עם כמה מופעים:
* **SignalR Redis Backplane** (או Azure SignalR Service), כדי שהודעה ממופע אחד תגיע ללקוח שמחובר למופע אחר.
* **Presence ב-Redis** (Set של Connection IDs עם TTL). משנים רק את `InMemoryPresenceTracker`, ושאר הקוד לא משתנה.

---

## 3. תיאור מפורט של ה-Agent

התשובות לפי סדר השאלות בסעיף 2.א במבחן:

| שאלה במבחן | סעיף |
|---|---|
| ארכיטקטורת ה-Agent: צורת המימוש, ואיך היא תומכת בהרחבה, אמינות ותחזוקה | 3.1 |
| מנגנון התקשורת: נימוק, יתרונות, חסרונות וגבולות אחריות | 3.2 |
| כיצד נחשף ה-Agent לעולם החיצוני | 3.3 |
| איזה מנגנון תקשורת נבחר ומדוע | 3.4 |
| לפחות שתי חלופות טכנולוגיות למימוש ה-Agent | 3.5 |
| כיצד מאומת כל מקור | 3.6 |
| מה קורה כשהשרת המרכזי לא זמין | 3.7 |
| כיצד מחברים מקור חדש בקלות | 3.8 |

### 3.1 ארכיטקטורת ה-Agent – צורת המימוש, ואיך היא תומכת בהרחבה, אמינות ותחזוקה

**שירות .NET עצמאי (Generic Host)** שמארח בתוך תהליך אחד:

1. **Kestrel Webhook** (`POST /ingest/{sourceId}`) למקורות שיודעים לשלוח (push).
2. **Source Adapters** (`IEventSourceAdapter`) כ-Background Services למקורות שצריך למשוך מהם (pull), למשל MQTT של רשת חיישנים או Polling של מערכת Legacy. במימוש הנוכחי זה Skeleton.
3. **Outbox מקומי (SQLite)** ו-**Forwarder** ברקע.

השירות רץ כ-Console בפיתוח וכ-**Windows Service** ב-Production (`AddWindowsService`). אפשר להריץ אותו גם כ-systemd או Container בלי שינוי קוד.

**למה זו הצורה המתאימה:** הדרישה היא רכיב שרץ ברציפות, מקבל אירועים ממקורות שונים, ולא תלוי בזמינות השרת המרכזי. שירות עצמאי עם Outbox מקומי עונה על שלושת התנאים: הוא חי בנפרד מהשרת, הוא נקודת כניסה אחת לכל סוגי המקורות (push ו-pull), והוא שומר כל אירוע על דיסק לפני שהוא מעביר אותו הלאה.

**המבנה הפנימי:** כל אירוע עובר בכל מקרה את אותו צינור, וכל שלב מוגדר מאחורי Interface:

```
Webhook / Adapter → ISourceAuthenticator → IEventNormalizer → IOutbox → ICentralServerClient
     (קליטה)           (אימות המקור)         (פורמט קנוני)      (שמירה)      (העברה לשרת)
```

**הרחבה**
* **מקור חדש:** רשומה בקונפיגורציה, ואם הפורמט חדש, מחלקת `IEventNormalizer` אחת (סעיף 3.8).
* **פרוטוקול קליטה חדש** (MQTT, Polling, קובץ): `IEventSourceAdapter` שמשתמש באותו צינור.
* **ערוץ תקשורת אחר לשרת** (למשל Broker בעתיד): מימוש חדש של `ICentralServerClient`. שאר ה-Agent לא משתנה.
* **Scale-out:** אפשר להריץ כמה Agents, כי כל אחד מהם מחזיק רק את ה-Outbox שלו, וה-Idempotency בשרת מונעת כפילויות.

**אמינות**
* אישור למקור רק אחרי שמירה לדיסק, ו-Retry ללא הגבלה כשהשרת לא זמין (סעיף 3.7).
* at-least-once ב-Agent + Idempotency בשרת = אירוע לא אובד ולא נכפל.
* Dead-letter לאירועים שנדחו: לא נמחקים, נשמרים לבדיקה.
* כשל של Adapter אחד לא מפיל את השירות: ה-Adapter מופעל מחדש אוטומטית, והשאר ממשיכים לעבוד.
* רץ כ-Windows Service, ולכן מערכת ההפעלה מפעילה אותו מחדש אם הוא נופל.

**תחזוקה**
* **שפה אחת ו-Contract משותף** (`FieldEvents.Contracts`) בין ה-Agent לשרת: שינוי בפורמט האירוע נבדק על ידי הקומפיילר בשני הצדדים.
* **כל שלב מאחורי Interface:** אפשר לבדוק כל שלב בנפרד (בדיקות HMAC ו-Normalizers ב-`FieldEvents.Agent.Tests`).
* **קונפיגורציה ולא קוד:** מקורות, סודות, כתובת השרת ו-Backoff נמצאים ב-appsettings. שינויי מקורות נטענים בלי Restart.
* **Fail fast בעלייה:** הגדרה חסרה או שגויה (כתובת שרת לא HTTPS, מפתח חסר, מקור בלי Normalizer) עוצרת את השירות מיד עם הודעה ברורה, במקום להיכשל בשקט אחר כך.
* **ניטור:** `GET /health` מחזיר את מספר האירועים שממתינים ב-Outbox, ו-Logs מובנים לכל אירוע (התקבל, הועבר, נכשל ולמה).
* **בלי תשתית נוספת:** SQLite הוא קובץ אחד, אין שרת DB או Broker שצריך להתקין ולתחזק ליד ה-Agent.

### 3.2 מנגנון התקשורת Agent ← שרת – יתרונות, חסרונות וגבולות אחריות

**HTTPS POST** ל-`/api/ingest/events`, אירוע אחד בכל בקשה, עם Header `X-Agent-Key`. ה-Header נבדק בשרת על ידי **Authentication Handler** ייעודי, כך שה-Endpoint מוגן ב-`[Authorize(Policy = "Agent")]` כמו כל Endpoint אחר. הנימוק לבחירה והחלופות שנדחו מפורטים בסעיף 3.4.

| יתרונות | חסרונות |
|---|---|
| פשוט למימוש, לבדיקה ולדיבאג (אפשר לשלוח בקשה ידנית מקובץ `.http`) | בקשה לכל אירוע: פחות יעיל בנפחים גבוהים (לא רלוונטי כאן) |
| עובר כל Firewall ו-Proxy ארגוני (פורט 443) | אין Fan-out: אם צרכן נוסף ירצה את האירועים, יידרש Broker |
| אין תשתית נוספת לתפעול, לניטור ולגיבוי | חד-כיווני: השרת לא יכול "לדחוף" ל-Agent (למשל עדכון קונפיגורציה). לא נדרש כרגע |
| קוד תגובה ברור (2xx / 4xx / 5xx), ולכן ה-Agent יודע אם לנסות שוב, לוותר או לסמן הצלחה | ה-Agent צריך לממש Retry בעצמו (ממומש ב-Forwarder) |
| אבטחה סטנדרטית: TLS + Authentication Handler, ושדרוג קל ל-mTLS | |

**גבולות אחריות:**
* ה-Agent אחראי ש-**כל אירוע שאושר למקור יגיע לשרת לפחות פעם אחת** (at-least-once).
* השרת אחראי ש-**אירוע שמגיע יותר מפעם אחת יעובד פעם אחת** (Idempotency).
* ביחד זה נותן **effectively-once**.

### 3.3 כיצד ה-Agent נחשף לעולם החיצוני

* **Webhook מעל HTTPS** – כתובת אחת לכל מקור: `POST https://agent/ingest/{sourceId}`. זו הדרך הנפוצה ביותר לאינטגרציה עם מערכות חיצוניות, וכל שפה וכל מערכת יודעות לשלוח HTTP POST.
* **Adapters** – למקורות שלא יכולים לקרוא לנו. ה-Agent מתחבר אליהם עם ה-Credentials שלו, ומזין את התוכן לאותו `IIngestionPipeline` שבו משתמש ה-Webhook, כך שהנרמול, ה-Outbox וההעברה משותפים לכולם.
* **הגבלת גודל:** `MaxRequestBodySize = 64KB`. אירוע הוא הודעה קצרה, ובקשה גדולה נדחית עוד לפני שהיא נקראת.
* **תגובות:** `202 Accepted` + `eventId` (נשמר בצורה עמידה ויועבר), `400` (תוכן לא תקין, המקור צריך לתקן), `401` (לא מאומת).

### 3.4 איזה מנגנון תקשורת נבחר ומדוע

**הבחירה:** HTTPS POST של אירוע אחד בכל בקשה, עם API Key של ה-Agent ו-EventId קבוע לכל אירוע (Idempotency Key). היתרונות, החסרונות וגבולות האחריות מפורטים בסעיף 3.2.

**למה נבחר:** האירועים קטנים ולא תכופים, והאמינות כבר מובטחת על ידי ה-Outbox ב-Agent. לכן ערוץ התקשורת צריך להיות פשוט ונתמך בכל מקום, ולא צריך להוסיף לו Durability משלו.

**חלופות שנשקלו לתקשורת:**

| חלופה | למה לא |
|---|---|
| Message Broker (RabbitMQ, Azure Service Bus) | נותן Durability, אבל ה-Outbox המקומי כבר נותן את זה. Broker מוסיף רכיב לתפעול, לניטור ולגיבוי, וגם נקודת כשל נוספת. **מתי כן:** הרבה Agents, הרבה צרכנים לאותו אירוע (Fan-out לאנליטיקה ול-BI), או נפחים גבוהים |
| gRPC | Streaming וביצועים טובים, אבל לא נדרשים בנפח של הודעות קצרות. דורש HTTP/2 מקצה לקצה, וזה בעייתי מאחורי חלק מה-Proxies הארגוניים |
| WebSocket / SignalR מה-Agent | חיבור קבוע מוסיף מורכבות (Reconnect, Heartbeat) בלי תועלת, כי התקשורת היא חד-כיוונית |

### 3.5 חלופות טכנולוגיות שנשקלו למימוש ה-Agent

| חלופה | יתרונות | למה נדחתה |
|---|---|---|
| **✅ שירות .NET עצמאי + Webhook + Outbox** | שליטה מלאה, עובד On-prem ובענן, Contract משותף עם השרת, ללא תשתית נוספת | **נבחרה** |
| Python (FastAPI) כשירות נפרד | מהיר לכתיבה, ספריות IoT טובות | שתי שפות ושני Toolchains. ה-Contract היה משוכפל ידנית בשני הצדדים. אין יתרון מהותי לתרחיש הזה |
| Serverless (Azure Functions / AWS Lambda) | אין שרתים לתחזק, סקייל אוטומטי | תלות בענן ספציפי. חיישנים ומערכות בשטח יושבים לרוב ברשת פנימית. Adapters רציפים (MQTT) לא מתאימים ל-Function |
| ה-Agent כחלק מהשרת המרכזי (אותו תהליך) | פחות רכיבים | **מבטל את הדרישה העיקרית:** אם השרת נופל, אין מי שיקבל אירועים. בנוסף, השרת נחשף ישירות לכל מקור |
| Message Broker (RabbitMQ / Kafka) במקום Agent | Durability ו-Fan-out מובנים | מקורות חיצוניים לא מדברים AMQP או Kafka, אז עדיין צריך שכבת קליטה ואימות. זו תשתית כבדה לתפעול בשביל נפח קטן של הודעות |

### 3.6 כיצד מאומת כל מקור

כל מקור מקבל **סוד משלו** (Shared Secret), וחותם על כל בקשה:

```
X-Source-Timestamp: 1764147600
X-Source-Signature: sha256=hex( HMAC-SHA256( secret, "{timestamp}.{raw body}" ) )
```

* **אותנטיות ושלמות:** רק מי שמחזיק בסוד יכול לייצר חתימה תקפה על **התוכן המדויק** הזה. שינוי של בייט אחד מבטל את החתימה.
* **הגנה מ-Replay:** ה-Timestamp הוא חלק מהמידע החתום, וחייב להיות בחלון של ±5 דקות.
* **הסוד לא עובר ברשת.** זה היתרון על API Key פשוט: גם אם בקשה נחשפת, הסוד לא נחשף.
* **סוד לכל מקור:** אם סוד של מקור אחד דולף, רק המקור הזה נחשף ואפשר לבטל רק אותו.
* השוואה ב-`FixedTimeEquals` כדי למנוע Timing attack. מקור לא קיים, מקור מושבת וחתימה שגויה מקבלים כולם אותו `401`, כך שאי אפשר לגלות אילו מקורות קיימים.
* **שיפורים ל-Production:** Cache של חתימות שכבר נראו בתוך החלון (Nonce) לחסימה מלאה של Replay, וגם mTLS למקורות שתומכים בו. ה-Dedup בשרת לפי `(SourceId, ExternalId)` כבר מנטרל שליחה כפולה של אותו אירוע.

### 3.7 מה קורה כשהשרת המרכזי לא זמין – כיצד האירוע לא נאבד

```mermaid
sequenceDiagram
    autonumber
    participant Src as Source
    participant Ag as Agent webhook
    participant Ob as Outbox (SQLite)
    participant Fw as Forwarder
    participant Api as Central server
    participant Db as SQL Server
    participant Hub as SignalR
    participant Dsp as Dispatcher UI

    Src->>Ag: POST /ingest/sensor-north (HMAC signed)
    Ag->>Ag: verify signature + timestamp
    Ag->>Ag: normalize -> canonical event, EventId = new Guid
    Ag->>Ob: INSERT (committed to disk)
    Ag-->>Src: 202 Accepted {eventId}
    Note over Ag,Ob: From here the event survives server outage / agent restart
    Ag->>Fw: signal (wake up)
    Fw->>Ob: read due events
    Fw->>Api: POST /api/ingest/events (X-Agent-Key)
    alt server down / 5xx / timeout
        Api--xFw: error
        Fw->>Ob: attempts++, next_attempt = now + backoff
        Note over Fw: retried forever, exponential backoff + jitter (cap 60s)
    else success
        Api->>Db: INSERT (PK = EventId, unique SourceId+ExternalId)
        Api->>Hub: EventCreated -> group "dispatchers"
        Hub-->>Dsp: real-time update (no refresh)
        Api-->>Fw: 201 Created (or 200 Duplicate)
        Fw->>Ob: DELETE
    end
```

נקודות חשובות:

1. **האישור למקור (`202`) נשלח רק אחרי Commit לדיסק.** SQLite עובד ב-WAL עם `synchronous=FULL`, ולכן גם נפילת חשמל רגע אחרי האישור לא מאבדת את האירוע.
2. **השרת לא זמין:** Retry ללא הגבלה עם Exponential Backoff ו-Jitter. כשל זמני לעולם לא גורם למחיקת אירוע. בזמן תקלה ה-Forwarder עוצר את ה-Batch ולא "מפציץ" את השרת.
3. **כשל קבוע** (השרת מחזיר `400`, כלומר שליחה חוזרת לא תעזור) מעביר את האירוע ל-**Dead-letter**: הוא מסומן ונשמר בטבלה, לא נמחק, וזמין לבדיקה ולהפעלה ידנית מחדש.
4. **`401/403` מטופלים כזמניים בכוונה:** הם מעידים על תקלת קונפיגורציה של המפתח. מחיקת אירועים בגלל טעות קונפיגורציה הייתה אובדן מידע. ברגע שהמפתח מתוקן, ה-Backlog מתרוקן.
5. **Duplicate:** אם השרת שמר את האירוע אבל התשובה אבדה, ה-Agent ישלח שוב עם **אותו EventId**. השרת יזהה הפרת PK, יחזיר `200 Duplicate=true` ו**לא** ישלח התראה כפולה.
6. **ה-Agent עצמו נופל:** ה-Outbox נמצא על דיסק, ובעלייה ה-Forwarder ממשיך מאיפה שהפסיק. אירועים שהגיעו בזמן שה-Agent היה למטה תלויים במדיניות ה-Retry של המקור. לכן ב-Production מריצים **שני Agents מאחורי Load Balancer**. זה עובד כי ה-Agent הוא Stateless מלבד ה-Outbox המקומי שלו.
7. **Health:** `GET /health` מחזיר את מספר האירועים הממתינים. זה המדד העיקרי לניטור ("ה-Outbox גדל, כלומר השרת לא מקבל").

> ✅ **אומת בפועל:** השרת הושבת, נשלחו שני אירועים שקיבלו `202`, `/health` הראה `pendingEvents=2`, ואחרי שהשרת עלה שניהם נמסרו ונשמרו ב-DB. הפירוט והלוגים: [בדיקת קצה לקצה של ה-Agent](verification/AGENT-E2E-2026-11-30.md).

### 3.8 כיצד מחברים מקור חדש למערכת בקלות

| סוג המקור | מה עושים |
|---|---|
| פורמט קנוני / קיים (Generic, Manual, ExternalSystem, Sensor) | מוסיפים רשומה ל-`Agent:Sources` ב-appsettings (Id, Type, Secret). **בלי שינוי קוד ובלי Restart**, כי הקונפיגורציה נטענת מחדש דרך `IOptionsMonitor` |
| פורמט חדש | מממשים `IEventNormalizer` (מחלקה אחת, Strategy Pattern), רושמים ב-DI ומוסיפים לקונפיגורציה |
| מקור שצריך למשוך ממנו | מממשים `IEventSourceAdapter` ורושמים ב-DI. ה-Adapter משתמש באותו Pipeline |

**השרת לא משתנה בכלל** (Open/Closed). בעלייה ה-Agent בודק שלכל מקור מוגדר יש Normalizer, ואם לא, הוא נכשל מיד (Fail fast) עם הודעה ברורה.

---

## 4. State Machine של האירוע – מצבים ותרשים מעברים

### 4.1 המצבים

| מצב | משמעות | סוג |
|---|---|---|
| `New` | אירוע נכנס וטרם הוקצה | ראשוני |
| `Assigned` | הוקצה לטכנאי, והטכנאי עוד לא התחיל לעבוד | מוקצה |
| `InProgress` | הטכנאי מטפל באירוע | ביניים |
| `WaitingForInfo` | הטיפול מושהה עד שיגיע מידע או חלק | ביניים |
| `Completed` | טופל ונסגר | סופי |
| `Cancelled` | בוטל (התרעת שווא, כפילות) | סופי |

### 4.2 תרשים מעברים

```mermaid
stateDiagram-v2
    [*] --> New : event received (system)
    New --> Assigned : assign [Dispatcher]
    New --> Cancelled : cancel [Dispatcher]

    Assigned --> InProgress : start work [Technician]
    Assigned --> Assigned : transfer [Dispatcher]
    Assigned --> Cancelled : cancel [Dispatcher]

    InProgress --> WaitingForInfo : pause [Technician]
    InProgress --> Completed : complete [Technician, Dispatcher]
    InProgress --> Assigned : transfer [Dispatcher]
    InProgress --> Cancelled : cancel [Dispatcher]

    WaitingForInfo --> InProgress : resume [Technician]
    WaitingForInfo --> Completed : close [Dispatcher]
    WaitingForInfo --> Assigned : transfer [Dispatcher]
    WaitingForInfo --> Cancelled : cancel [Dispatcher]

    Completed --> [*]
    Cancelled --> [*]
```

### 4.3 החלטות תכנון ומענה לדרישות

* **טבלה מפורשת אחת** (`EventStateMachine.Transitions`) שממפה `(From, To)` לרשימת התפקידים המורשים. **מה שלא בטבלה, אסור.** אין דרך להגיע לכל מצב מכל מצב.
* **שני סוגי דחייה:** `InvalidStateTransitionException` למעבר שלא קיים במחזור החיים (HTTP 409), ו-`TransitionForbiddenException` למעבר שקיים אבל התפקיד לא מורשה לבצע (HTTP 403). ההפרדה עוזרת גם ל-UI וגם לדיבאג.
* **האכיפה ב-Aggregate:** ה-Properties הם `private set`, וכל שינוי עובר רק דרך `ChangeStatus` או `AssignTo`. אי אפשר לעקוף את ה-State Machine מה-Controller או מ-Service.
* **טכנאי פועל רק על אירוע שמוקצה לו.** הבדיקה נעשית ב-Domain, לא רק ב-API.
* **`Assigned` דורש טכנאי** ולכן מגיעים אליו רק דרך `AssignTo`. ניסיון `ChangeStatus(Assigned)` נדחה.
* **העברה (Transfer):** מ-`Assigned` הסטטוס נשאר `Assigned`, רק הטכנאי מתחלף ונרשמת רשומת Assignment. מ-`InProgress` או `WaitingForInfo` האירוע חוזר ל-`Assigned`, כי הטכנאי החדש צריך להתחיל את הטיפול בעצמו.
* **היסטוריה:** כל מעבר נשמר ב-`EventStatusHistory` עם From, To, ChangedBy, ChangedAt ו-Note. גם יצירת האירוע נרשמת (`null → New`, על ידי System). ההיסטוריה מוצגת במסך פרטי האירוע.
* **ה-UI לא מנחש:** ה-API מחזיר `availableStatusChanges`, כלומר המעברים שהמשתמש **הזה** רשאי לבצע **עכשיו**. הלקוח מציג רק כפתורים לפעולות האלה, אבל השרת עדיין אוכף כל בקשה.
* **למה לא ספרייה (Stateless)?** יש 6 מצבים ו-12 מעברים. טבלה סטטית קריאה יותר ב-Review, ניתנת לבדיקה מלאה, ושומרת על ה-Domain בלי תלויות. ספרייה הייתה משתלמת אם היו נדרשים מצבים היררכיים או Workflow שמוגדר בזמן ריצה.
* **בדיקות:** כל מעבר חוקי, מעברים לא חוקיים לכל תפקיד, הרשאות, מצבים סופיים, רישום היסטוריה, העברה, ומקרה שבו מעבר לא חוקי לא משנה את המצב (`tests/FieldEvents.Domain.Tests`).

---

## 5. מודל נתונים

```mermaid
erDiagram
    Users ||--o{ Events : "assigned technician"
    Users ||--o{ PushSubscriptions : has
    Events ||--o{ EventStatusHistory : has
    Events ||--o{ EventAssignments : has
    Events ||--o{ EventComments : has
    Events ||--o{ ClaimRequests : has
    Users ||--o{ EventStatusHistory : "changed by"

    Users {
        uniqueidentifier Id PK
        nvarchar UserName UK
        nvarchar DisplayName
        nvarchar PasswordHash "PBKDF2-SHA256"
        nvarchar Role "Dispatcher | Technician"
        bit IsActive
    }
    Events {
        uniqueidentifier Id PK "= Agent EventId (idempotency key)"
        nvarchar SourceId
        nvarchar ExternalId "unique with SourceId"
        nvarchar Title
        nvarchar Description
        nvarchar LocationText
        float Latitude
        float Longitude
        nvarchar Priority
        nvarchar Status
        uniqueidentifier AssignedTechnicianId FK
        datetimeoffset OccurredAt
        datetimeoffset CreatedAt "clustered index"
        datetimeoffset UpdatedAt
        rowversion RowVersion "optimistic concurrency"
    }
    EventStatusHistory {
        bigint Id PK
        uniqueidentifier EventId FK
        nvarchar FromStatus
        nvarchar ToStatus
        uniqueidentifier ChangedByUserId FK "null = system"
        datetimeoffset ChangedAt
        nvarchar Note
    }
    EventAssignments {
        bigint Id PK
        uniqueidentifier EventId FK
        uniqueidentifier FromTechnicianId FK
        uniqueidentifier ToTechnicianId FK
        uniqueidentifier AssignedByUserId FK
        datetimeoffset AssignedAt
    }
    PushSubscriptions {
        uniqueidentifier Id PK
        uniqueidentifier UserId FK
        nvarchar Endpoint
        nvarchar P256dh
        nvarchar Auth
        datetimeoffset CreatedAt
    }
    EventComments {
        uniqueidentifier Id PK
        uniqueidentifier EventId FK
        uniqueidentifier AuthorUserId FK
        nvarchar Text
        datetimeoffset CreatedAt
    }
    ClaimRequests {
        uniqueidentifier Id PK
        uniqueidentifier EventId FK
        uniqueidentifier TechnicianId FK
        nvarchar Status "Pending | Approved | Rejected"
        datetimeoffset RequestedAt
        uniqueidentifier DecidedByUserId FK
    }
```

**החלטות:**

* **`Events.Id` מגיע מה-Agent ולא נוצר ב-DB.** הוא ה-Idempotency Key, ו-PK כפול מזוהה על ידי ה-DB. **לא** משתמשים ב-"check then insert", שנכשל תחת מקביליות.
* **Dedup שני:** Unique Index על `(SourceId, ExternalId)` (מסונן ל-NOT NULL). מכסה מקור ששולח את אותו אירוע פעמיים, למשל בגלל Retry בצד המקור.
* **PK לא Clustered, Clustered Index על `CreatedAt`:** GUID רנדומלי כ-Clustered Key גורם ל-Fragmentation. סדר ההכנסה הטבעי הוא לפי זמן.
* **Enums נשמרים כמחרוזות:** ה-DB קריא לתמיכה ולדוחות, ושינוי סדר ב-Enum לא משבש נתונים קיימים. העלות היא כמה בתים לשורה, זניח.
* **`RowVersion`:** מגן מעדכון מקביל של סדרן וטכנאי על אותו אירוע. מתורגם ל-`409 Concurrent update`.
* **היסטוריה Append-only:** טבלאות היסטוריה לא מתעדכנות, רק מתווספות. זה נותן Audit מלא.
* **Schema:** `EnsureCreated` כדי שהמבחן ירוץ בלי צעדי הגדרה. ב-Production משתמשים ב-EF Migrations שמופעלות ב-Pipeline.

---

## 6. מנגנון אבטחה ואימות

התשובות לפי סדר הדרישות במבחן.

### 6.1 אימות משתמשים – המנגנון שנבחר ונימוק

* **JWT Bearer** (HS256), תוקף 8 שעות, Claims: `sub`, `role`, `name`. סיסמאות נשמרות כ-PBKDF2-SHA256 (100K iterations, Salt לכל סיסמה).
* **SignalR** משתמש באותו JWT. דפדפן לא יכול לשלוח Header ב-WebSocket, ולכן הטוקן נשלח ב-Query string **רק עבור `/hubs`** ומעל TLS.
* **למה JWT:** Stateless, עובד באותה צורה מול REST ומול SignalR, ולא דורש Session store.

| חלופה | שיקול |
|---|---|
| **OIDC מול IdP ארגוני (Entra ID / Keycloak)** | **הבחירה הנכונה ל-Production:** SSO, MFA וניהול משתמשים מרכזי. במבחן אין IdP, אז השרת מנפיק בעצמו. המעבר דורש לשנות רק את `JwtTokenService` ואת ה-Configuration של JwtBearer, וה-Policies נשארות |
| Cookie + Session | עמיד יותר ל-XSS (httpOnly), אבל דורש CSRF protection ו-Sticky sessions או Session store |
| **ה-trade-off שנבחר** | הטוקן נשמר ב-`localStorage` כי זה פשוט ועובד עם `accessTokenFactory` של SignalR. הסיכון הוא XSS. Angular מבצע Sanitization כברירת מחדל, וב-Production מוסיפים CSP, Token קצר ו-Refresh token ב-httpOnly cookie |

### 6.2 הפרדת הרשאות בין סדרן לטכנאי – אכיפה בצד השרת

1. **Endpoint:** `[Authorize(Policy = "Dispatcher")]` על הקצאה, העברה ורשימת טכנאים, ו-`Policy = "Agent"` על Ingest.
2. **נתונים:** `EventQueryService` מחזיר לטכנאי **רק** את האירועים שלו. השרת לא שולח ללקוח מידע שהוא לא רשאי לראות. גישה לפרטי אירוע של טכנאי אחר מחזירה `403`.
3. **Domain:** ה-State Machine בודק את התפקיד לכל מעבר, ו-`ChangeStatus` בודק שהטכנאי הוא המוקצה.

ה-Guards ב-Angular הם **UX בלבד** (מסתירים מסכים). גם אם הם נעקפים, השרת יחזיר 403.

### 6.3 אימות מקורות חיצוניים המדווחים ל-Agent

* **מקור ← Agent:** חתימת HMAC-SHA256 עם סוד נפרד לכל מקור ו-Timestamp נגד Replay. הפירוט המלא בסעיף 3.6.
* **Agent ← שרת:** API Key לכל Agent (אפשר כמה מפתחות במקביל לצורך רוטציה), שנבדק ב-Authentication Handler ייעודי עם השוואה ב-Constant-time. שדרוג ל-Production: mTLS או OAuth2 Client Credentials.

### 6.4 הצפנת תקשורת על כלל הערוצים

| ערוץ | הצפנה |
|---|---|
| מקורות ← Agent | HTTPS (TLS) |
| Agent ← שרת | HTTPS (TLS) |
| דפדפן ← API | HTTPS (TLS), ו-HSTS מחוץ ל-Development |
| דפדפן ↔ SignalR | WSS (WebSocket מעל TLS) |
| שרת ← דפדפן (Web Push) | התוכן מוצפן מקצה לקצה (RFC 8291), ושירות ה-Push של הדפדפן לא יכול לקרוא אותו |
| שרת ← SQL Server | ב-Production: `Encrypt=True` עם תעודה תקפה (ב-LocalDB המקומי אין תעבורת רשת) |

**Secrets:** בקבצי appsettings הם מסומנים `DEV-ONLY`. ב-Production הם נטענים מ-Environment variables או מ-Key Vault, ולעולם לא נשמרים ב-Git.

---

## 7. התנהגות המערכת כאשר אחד הרכיבים אינו זמין

| רכיב לא זמין | מה קורה | למה אין אובדן מידע |
|---|---|---|
| **השרת המרכזי** | ה-Agent ממשיך לקבל אירועים ומחזיר 202. האירועים מצטברים ב-Outbox, ו-Retry עם Backoff. הלקוחות מראים "reconnecting" | Outbox על דיסק, ו-EventId קבוע מבטיח שלא ייווצרו כפילויות כשהשרת חוזר |
| **SQL Server** | ה-Ingest נכשל (5xx, אחרי `EnableRetryOnFailure`), ולכן ה-Agent מנסה שוב. פעולות משתמשים מחזירות שגיאה | האירוע לא נמחק מה-Outbox עד שמתקבל 2xx |
| **ה-Agent** | מקורות מקבלים Connection refused ומסתמכים על ה-Retry שלהם | ה-Outbox שורד Restart. ב-Production: שני Agents מאחורי LB |
| **SignalR / חיבור הלקוח** | `withAutomaticReconnect` (0, 2, 5, 10, 30 שניות) + **Stateful Reconnect**: הודעות שנשלחו בזמן ניתוק קצר נשמרות בשרת ונשלחות שוב. אחרי Reconnect, טעינה מלאה מה-API. בזמן הניתוק המשתמש נחשב "לא מחובר" ומקבל Push | ה-DB הוא מקור האמת, וה-UI תמיד מסתנכרן מחדש |
| **שירות ה-Push של הדפדפן** | Push נכשל ונרשם ב-Log, וזה לא מפיל את הפעולה העסקית | האירוע שמור. המשתמש יראה אותו בכניסה הבאה |
| **כשל בשליחת התראה אחרי שמירה** | נרשם ב-Log, וה-Ingest מחזיר הצלחה | ההתראה היא נגזרת. השמירה היא מה שחשוב |
| **מקור שולח תוכן לא תקין** | `400` למקור, והאירוע לא נכנס ל-Outbox | המקור יודע מיד שצריך לתקן (Fail fast) |
| **השרת דוחה אירוע (400)** | Dead-letter ב-Outbox | נשמר לבדיקה ולהפעלה ידנית מחדש, לא נמחק |

השורה הראשונה בטבלה (השרת המרכזי לא זמין) נבדקה בפועל. ראו [בדיקת קצה לקצה של ה-Agent](verification/AGENT-E2E-2026-11-30.md), סעיף 5.

---

## 8. Trade-offs ובחירות טכנולוגיות מנומקות

| החלטה | מה הרווחנו | על מה ויתרנו / מה המחיר |
|---|---|---|
| Outbox מקומי במקום Broker | אפס תשתית נוספת ואמינות מלאה | אין Fan-out לצרכנים נוספים. כשיידרש, מוסיפים Broker מאחורי `ICentralServerClient` |
| HTTP לכל אירוע (לא Batch) | פשטות ו-Idempotency פר אירוע | פחות יעיל בנפחים גבוהים, לא רלוונטי כאן |
| HMAC במקום mTLS למקורות | קל לכל מקור לממש (גם Script פשוט) | ניהול סודות. mTLS עדיף למקורות שתומכים בו |
| Presence בזיכרון | פשוט, מהיר, נכון למופע יחיד | לא שורד Restart (נבנה מחדש תוך שניות) ולא מתאים ל-Scale-out בלי Redis |
| Notifications כ-Best-effort | פשטות, ואין תלות של לוגיקה עסקית בערוץ | צריך Reload ב-Reconnect (ממומש) |
| `EnsureCreated` במקום Migrations | המבחן רץ בלי צעדים מקדימים | ב-Production חובה Migrations |
| JWT ב-localStorage | פשוט ועובד עם SignalR | חשוף ל-XSS. מוסבר בסעיף 6 |
| טבלת State Machine ידנית | שקיפות, בדיקות ואפס תלויות | אם ה-Workflow יהפוך לדינמי (קונפיגורבילי), יידרש מנוע |
| Clean layers | בדיקות בלי תשתית והחלפת Adapters | יותר פרויקטים. נמנעתי מ-MediatR/CQRS כדי לא להגזים |

---

## נספח א – שאלת בונוס: תמיכה במצב Offline לטכנאי

### א.1 אילו נתונים נשמרים מקומית ואיך

* **IndexedDB** (דרך ספרייה כמו Dexie), כי localStorage קטן, סינכרוני ולא מתאים לנתונים מובנים:
  * **Snapshot של האירועים המוקצים לטכנאי** (כולל `version` / `RowVersion` של כל אירוע) והיסטוריה מקוצרת.
  * **Outbox של פעולות** (`pendingCommands`): כל פעולה שבוצעה Offline נשמרת כפקודה, לא כמצב סופי. לדוגמה: `{ commandId: uuid, eventId, type: "ChangeStatus", to: "InProgress", baseVersion, createdAt, note }`.
  * נתוני עזר: רשימת המצבים והמעברים המותרים (כדי לחסום מעברים לא חוקיים גם Offline), ופרטי משתמש.
* **Angular Service Worker (`@angular/service-worker`)** כדי שהאפליקציה עצמה (HTML, JS, CSS) תיטען בלי רשת. זו בעצם הפיכה ל-PWA.
* **אבטחה:** ההתנתקות מוחקת את ה-IndexedDB. נתונים רגישים אפשר להצפין עם מפתח שנגזר מהסשן (WebCrypto).

### א.2 סנכרון פעולות Offline עם חזרת החיבור

1. זיהוי חיבור: אירועי `online`, הצלחה של `/health`, ו-Reconnect של SignalR.
2. **שליחת ה-Outbox לפי הסדר** ל-Endpoint ייעודי, `POST /api/sync/commands`, עם `commandId` כ-**Idempotency Key**. זה אותו עיקרון כמו Agent←שרת: אם התשובה אבדה, שליחה חוזרת לא תבצע פעמיים. השרת שומר טבלה `ProcessedCommands`.
3. **כל פקודה עוברת את אותו State Machine בשרת.** אין "כתיבת מצב" ישירה, ולכן כל החוקים וההרשאות נאכפים גם על פעולות Offline.
4. אחרי שה-Outbox מתרוקן: **Pull** של מצב עדכני (`GET /api/events?changedSince=...`) ודריסת ה-Snapshot המקומי. השרת הוא מקור האמת.
5. **Background Sync API** (במקום שנתמך) מאפשר לסנכרן גם כשהמשתמש סגר את הלשונית.

### א.3 טיפול בקונפליקטים

**העיקרון: שולחים כוונה (Command), לא מצב, והשרת מכריע לפי ה-State Machine.**

| תרחיש | פתרון |
|---|---|
| הטכנאי סימן `InProgress` Offline, ובשרת הסדרן **ביטל** את האירוע | המעבר `Cancelled → InProgress` לא חוקי, ולכן השרת דוחה. הטכנאי מקבל הודעה ברורה ("האירוע בוטל על ידי הסדרן ב-10:42") והפעולה מסומנת "נדחתה" במסך |
| הטכנאי עדכן Offline, ובינתיים האירוע **הועבר לטכנאי אחר** | השרת דוחה (הטכנאי כבר לא המוקצה). האירוע יורד מהרשימה המקומית עם הודעה |
| שינוי שלא מתנגש (למשל הערה) על אירוע שהשתנה בשרת | `baseVersion` שונה מהגרסה הנוכחית, אבל הפקודה עדיין חוקית מהמצב הנוכחי, ולכן היא מתקבלת. Commands שמתמזגים (הערות הן Append-only) לא דורשים התערבות |
| שתי פעולות סטטוס מתנגשות שחוקיות שתיהן | מדיניות מפורשת: **פעולות סדרן גוברות** (לסדרן יש תמונה מלאה), והטכנאי מקבל הודעה. כל מקרה נרשם ב-History עם `source=offline-sync` לצורך Audit |
| מקרה עמום | הצגה למשתמש ("השרת: X, אצלך: Y") והחלטה ידנית. נדיר, כי ה-State Machine פותר את רוב המקרים אוטומטית |

**למה לא Last-write-wins על מצב?** כי זה עוקף את ה-State Machine ויכול "להחיות" אירוע שבוטל. **למה לא CRDT?** כי זה כבד מדי. רוב הנתונים כאן הם מעברי מצב עם חוקים, לא טקסט שנערך במקביל.

**שינויים נדרשים בשרת:** Endpoint ל-Sync עם Idempotency, `changedSince` ב-API, ו-`RowVersion` שנחשף ב-DTOs. ה-Domain וה-State Machine **לא משתנים**, וזו העדות לכך שהחלוקה לשכבות נכונה.

---

## נספח ב – מה ממומש ומה ברמת Skeleton

| יכולת | סטטוס |
|---|---|
| מקור ← Agent ← שרת ← DB ← התראה בזמן אמת לסדרן (**ה-Flow הנדרש**) | ✅ ממומש מקצה לקצה |
| Outbox, Retry, Dead-letter, Idempotency | ✅ |
| אימות HMAC, Agent API key, JWT + Roles | ✅ |
| State Machine + היסטוריה + Unit Tests | ✅ |
| Web Push לסדרן לא מחובר + Service Worker + Deep link | ✅ |
| Presence של טכנאים בלוח הסדרן | ✅ |
| הקצאה והעברה + התראה לשני הטכנאים | ✅ (בסיסי) |
| שינוי סטטוס מהמסך לפי הרשאות | ✅ (בסיסי) |
| שינוי עדיפות, בקשת Claim, הערות טכנאי | 🟡 Skeleton: Endpoints, Domain, טבלאות, Interfaces. מחזיר `501` |
| Pull adapters (MQTT) | 🟡 Interface + Hosted service + Stub |
| מצב Offline | 📄 תכנון בלבד (נספח א) |

ה-Flow של ה-Agent (מקור ← Agent ← שרת ← DB), כולל עמידות כשהשרת לא זמין, אומת בהרצה אמיתית: [בדיקת קצה לקצה של ה-Agent](verification/AGENT-E2E-2026-11-30.md).

---

## נספח ג – שימוש בכלי AI ומקורות עזר

**כלי AI:** Claude (Anthropic), דרך Claude Code, שימש ל:
* תכנון ראשוני של הארכיטקטורה ולטיוטה של המסמך הזה.
* כתיבת טיוטת קוד לרכיבים ולבדיקות היחידה.
* הרצת בדיקת קצה לקצה של ה-Agent ותיקון התקלות שנמצאו בה (פירוט בהמשך).

**מה נבדק:**
* **בדיקות יחידה:** 73/73 עוברות (Agent 13, Domain 50, Application 10). ביניהן: חתימה שגויה, תוכן ששונה ו-Replay עם Timestamp ישן נדחים, וכל מעברי ה-State Machine.
* **קצה לקצה, בהרצה אמיתית של השרת וה-Agent מול LocalDB:**
  * אירוע חתום מקבל `202` ומגיע לטבלת `Events`.
  * חתימה שגויה מקבלת `401`.
  * השרת הושבת, נשלחו שני אירועים, והם הגיעו ל-DB אחרי שהשרת עלה (Outbox + Retry).
  * הפירוט והלוגים: [docs/verification/AGENT-E2E-2026-11-30.md](verification/AGENT-E2E-2026-11-30.md).

**החלטות שהתקבלו במהלך הבדיקה:**
* **גבולות התיקונים:** הארכיטקטורה וההתנהגות (Outbox, HMAC, Retry) לא שונו. תוקן רק מה שלא עבד.
* **תעודת HTTPS:** בדיקת התעודה לא כובתה בקוד. במקום זה נבדק שתעודת הפיתוח מאושרת במחשב.
* **חולשת אבטחה בתלות עקיפה:** `Newtonsoft.Json 10.0.3`, שנכנסת דרך WebPush, הוחלפה בגרסה 13.0.4 בהפניה ישירה ב-`FieldEvents.Infrastructure`. לא הופעלה נעילת גרסאות כללית לכל החבילות העקיפות, כדי לא לשנות את כל הפרויקט בשביל חבילה אחת.

**מקורות ותיעוד רשמי שהמימוש נשען עליהם:**

| נושא | מקור |
|---|---|
| SignalR – אימות והרשאות, כולל Token ב-Query string | [ASP.NET Core SignalR: Authentication and authorization](https://learn.microsoft.com/aspnet/core/signalr/authn-and-authz) |
| SignalR – Groups ומשתמשים | [Manage users and groups in SignalR](https://learn.microsoft.com/aspnet/core/signalr/groups) |
| EF Core – Backing fields | [EF Core: Backing Fields](https://learn.microsoft.com/ef/core/modeling/backing-field) |
| EF Core – Concurrency | [EF Core: Handling Concurrency Conflicts](https://learn.microsoft.com/ef/core/saving/concurrency) |
| Web Push בדפדפן | [MDN: Push API](https://developer.mozilla.org/docs/Web/API/Push_API), [MDN: Service Worker API](https://developer.mozilla.org/docs/Web/API/Service_Worker_API) |
| פרוטוקול Web Push ו-VAPID | [RFC 8030](https://www.rfc-editor.org/rfc/rfc8030), [RFC 8291](https://www.rfc-editor.org/rfc/rfc8291), [RFC 8292](https://www.rfc-editor.org/rfc/rfc8292) |
| חתימת Webhooks ב-HMAC + Timestamp | [GitHub: Validating webhook deliveries](https://docs.github.com/webhooks/using-webhooks/validating-webhook-deliveries), [Stripe: Webhooks](https://docs.stripe.com/webhooks) |
| Outbox (Store-and-forward) | [microservices.io: Transactional outbox](https://microservices.io/patterns/data/transactional-outbox.html) |
| החולשה ב-Newtonsoft.Json | [GHSA-5crp-9r3c-p9vr](https://github.com/advisories/GHSA-5crp-9r3c-p9vr) |
