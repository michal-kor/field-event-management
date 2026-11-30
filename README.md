# Field Event Management System

מערכת לניהול אירועי שטח בזמן אמת: אירוע נכנס ממקור חיצוני (חיישן, מערכת חיצונית או דיווח ידני), עובר דרך **Agent** לשרת המרכזי, נשמר ב-SQL Server, והסדרן רואה אותו מיד במסך. אם הדפדפן שלו סגור, הוא מקבל התראת Push.

📐 **מסמך הארכיטקטורה המלא, עם כל ההחלטות והנימוקים:** [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)

| רכיב | טכנולוגיה |
|---|---|
| Agent | .NET 10 Worker (Generic Host) + Kestrel webhook + SQLite outbox |
| Server | ASP.NET Core 10, EF Core, SignalR, Web Push (VAPID), JWT |
| DB | SQL Server (LocalDB לפיתוח) |
| Client | Angular 21 (zoneless, signals, standalone components, `@angular/build` / esbuild + Vite) |
| Tests | xUnit v3 (server), Vitest (client) |

---

## דרישות מקדימות (Windows)

1. **.NET 10 SDK** – https://dotnet.microsoft.com/download (בדיקה: `dotnet --version`)
2. **Node.js 24 LTS** – https://nodejs.org (בדיקה: `node --version`). Angular 21 תומך ב-`^20.19`, `^22.12` או `^24`.
3. **SQL Server LocalDB** – חינמי, ואין צורך ב-Docker:
   * אם מותקן Visual Studio עם ה-Workload "ASP.NET and web development" או "Data storage", הוא כבר מותקן.
   * אחרת, מורידים את **SQL Server Express** (https://www.microsoft.com/sql-server/sql-server-downloads), ובהתקנה בוחרים **Download Media → LocalDB** ומריצים את `SqlLocalDB.msi`.
   * בדיקה: `sqllocaldb info`. הפלט אמור להכיל `MSSQLLocalDB`.
4. **אמון בתעודת הפיתוח של HTTPS** (פעם אחת):
   ```powershell
   dotnet dev-certs https --trust
   ```

> **הסביבה פתוחה ב-Visual Studio 2026** דרך `FieldEvents.slnx`, פורמט ה-Solution החדש שהוא ברירת המחדל ב-.NET 10. אפשר גם לעבוד מ-VS Code או מ-Rider.
>
> **יש לך רק .NET 8?** משנים `net10.0` ל-`net8.0` ב-`Directory.Build.props`, ואת גרסאות חבילות `Microsoft.*` ל-`8.0.x` ב-`Directory.Packages.props`.
>
> **SQL Server מלא במקום LocalDB?** משנים את `ConnectionStrings:FieldEvents` ב-`src/FieldEvents.Api/appsettings.json`.

---

## הרצה

פותחים **3 חלונות טרמינל** בתיקיית השורש של הפרויקט:

```powershell
# 1. השרת המרכזי – https://localhost:7001
#    בהרצה הראשונה ה-DB נוצר אוטומטית, ונוצרים משתמשי דמו
dotnet run --project src/FieldEvents.Api

# 2. ה-Agent – https://localhost:7101
dotnet run --project src/FieldEvents.Agent

# 3. הלקוח – http://localhost:4200
cd client
npm install
npm start
```

**משתמשי דמו** (סיסמה לכולם: `Pass123!`):

| משתמש | תפקיד |
|---|---|
| `dispatcher` | סדרן |
| `tech1`, `tech2` | טכנאים |

---

## הדגמת ה-Flow מקצה לקצה

1. נכנסים ל-http://localhost:4200 כ-`dispatcher` ולוחצים **Enable notifications** (ומאשרים בדפדפן).
2. בטרמינל רביעי, שולחים אירוע כאילו הגיע ממקור חיצוני. הסקריפט חותם עליו ב-HMAC עם הסוד של המקור:
   ```powershell
   .\tools\send-event.ps1                 # התראת חיישן
   .\tools\send-event.ps1 -Kind manual    # דיווח ידני
   # או ב-Python:
   python tools/send_event.py --insecure
   ```
3. **התוצאה:** האירוע מופיע מיד בטבלה של הסדרן, עם הדגשה ו-Toast, בלי רענון.

### בדיקות נוספות שכדאי להראות

| תרחיש | איך | מה אמור לקרות |
|---|---|---|
| **דפדפן סגור (Push)** | סוגרים את הלשונית או את הדפדפן ושולחים אירוע | התראת Windows. לחיצה עליה פותחת את מסך האירוע |
| **השרת נפל** | עוצרים את ה-Api (Ctrl+C), שולחים 2–3 אירועים, ומפעילים אותו שוב | ה-Agent מחזיר `202` ושומר ב-Outbox (בודקים ב-`https://localhost:7101/health`). כשהשרת עולה, כל האירועים מגיעים |
| **חתימה לא תקינה** | `.\tools\send-event.ps1 -BadSignature` | `401` מה-Agent, והאירוע לא נכנס |
| **Idempotency** | בקשה 4 ב-`src/FieldEvents.Api/FieldEvents.Api.http`, פעמיים | בפעם השנייה: `200` עם `duplicate: true`, ואין התראה כפולה |
| **Presence** | מתחברים כ-`tech1` בחלון Incognito | בלוח של הסדרן, הסטטוס של tech1 משתנה ל-online בזמן אמת |
| **הקצאה, העברה, State Machine** | הסדרן מקצה ל-tech1. tech1 נכנס לאירוע ורואה רק את הכפתורים המותרים לו. אחר כך מעבירים ל-tech2 | שני הטכנאים מתעדכנים, וההיסטוריה מוצגת במסך האירוע |

---

## גרסאות וכלים (נבדק בנובמבר 2026)

| כלי | גרסה | הערה |
|---|---|---|
| .NET | 10 LTS, חבילות 10.0.15 | עדכון האבטחה של נובמבר 2026. ‎.NET 11 כבר יצא, אבל הוא STS, ולכן נבחר LTS במכוון |
| Angular | 21.2.x | Zoneless כברירת מחדל, Vitest, `@angular/build` |
| TypeScript | 5.9 | הגרסה ש-Angular 21 דורש |
| SignalR client | `@microsoft/signalr` 10.x | תואם לשרת .NET 10, כולל Stateful Reconnect |
| xUnit | v3 | |
| OpenAPI | מובנה ב-ASP.NET Core | `https://localhost:7001/openapi/v1.json` (בפיתוח) |

## בדיקות

```powershell
dotnet test            # .NET: Domain / Application / Agent

cd client
npm test               # Angular: Vitest (ברירת המחדל ב-Angular 21)
```

* `FieldEvents.Domain.Tests` – **State Machine**: כל מעבר חוקי, דחיית מעברים לא חוקיים, הרשאות לפי תפקיד, מצבים סופיים, רישום היסטוריה והעברה בין טכנאים.
* `FieldEvents.Application.Tests` – Idempotency של קליטת אירועים, כשל בהתראה שלא מכשיל את השמירה, ובחירת ערוץ התראה (מחובר: SignalR, לא מחובר: Push).
* `FieldEvents.Agent.Tests` – אימות HMAC (חתימה שגויה, תוכן ששונה, Replay) ו-Normalizers.
* `client/**/*.spec.ts` – עדכון רשימת האירועים בזמן אמת (פונקציה טהורה) ו-ToastService.

---

## מבנה הריפו

```
docs/ARCHITECTURE.md          מסמך הארכיטקטורה
docs/verification/            תיעוד בדיקות קצה לקצה + לוגים
src/
  FieldEvents.Contracts       החוזה בין ה-Agent לשרת
  FieldEvents.Domain          ישויות + State Machine (ללא תלויות)
  FieldEvents.Application     Use cases + Interfaces (Ports)
  FieldEvents.Infrastructure  EF Core, Web Push, Presence, Password hashing
  FieldEvents.Api             Controllers, SignalR Hub, Auth
  FieldEvents.Agent           השירות העצמאי: Webhook, Outbox, Forwarder
tests/                        xUnit v3
client/                       Angular
tools/                        סימולציית מקורות חיצוניים (PowerShell / Python)
```

## מה ממומש ומה ברמת Skeleton

* ✅ **ממומש מקצה לקצה:** מקור ← Agent ← שרת ← DB ← התראה בזמן אמת לסדרן (SignalR), ו-Web Push לסדרן לא מחובר.
* ✅ **ממומש בבסיסו:** הקצאה והעברה, שינוי סטטוס לפי State Machine, היסטוריה, ו-Presence של טכנאים.
* 🟡 **Skeleton** (Interfaces, Endpoints, טבלאות, מחזיר `501`): שינוי עדיפות, בקשת Claim, הערות טכנאי, ו-Pull adapters (MQTT).
* 📄 **תכנון בלבד:** מצב Offline (שאלת הבונוס בסוף המסמך).

## Production checklist (מחוץ ל-Scope)

* Secrets ב-Key Vault או ב-Environment variables במקום appsettings.
* EF Migrations במקום `EnsureCreated`.
* OIDC מול IdP ארגוני במקום JWT שהשרת מנפיק בעצמו.
* Redis backplane ל-SignalR ו-Presence ב-Redis, ל-Scale-out.
* שני Agents מאחורי Load Balancer, וניטור על גודל ה-Outbox.

## שימוש בכלי AI

ראו סעיף 7.5 במסמך הארכיטקטורה ([`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)).
