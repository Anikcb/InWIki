# InWiki

**An AI-powered internal wiki for companies.** Employees ask questions in plain language ("How many days of leave do I get?", "What is my salary?") and get answers **only from the company's own documents**, and only from the documents they are allowed to see. Everything runs locally, so no company data goes to an outside AI service.

![An Admin asks about annual leave. The answer cites source 1, and the side panel shows the handbook passage it came from.](screenshots/ask-admin.png)

## Tech stack

| Layer | Technology | Why I used it |
|---|---|---|
| Frontend | **Angular 22**, TypeScript, signals | Single-page app; a signal store keeps a chat streaming while you switch pages |
| Backend | **ASP.NET Core 10** minimal API, **CQRS** | Every use case is one small command or query with its own validator and handler, so rules are easy to test |
| AI | **Ollama** (**llama3.2** + **nomic-embed-text**), **Microsoft.Extensions.AI** | Runs locally, so company data never leaves the server; the abstraction makes models swappable |
| Search | **Qdrant** vector database | Semantic search with payload filters, used to enforce who can see what |
| Data | **EF Core** + **SQLite** | Users, roles, documents and saved chats, with migrations |
| Auth | **JWT**, role-based policies, security stamps | Three roles (Member, Editor, Admin); role or password changes sign out old sessions |
| Real-time | **Server-Sent Events** | Answers stream word by word instead of after a long wait |
| Background | **BackgroundService** + **Channels** | Uploads are queued and processed without blocking requests |
| Other | **PdfPig**, **MailKit** | Page-aware PDF text for citations; invitation and reset emails |
| DevOps | **Docker Compose** | One command starts the app, Qdrant and Ollama |
| Testing | **xUnit** (130 tests), **Vitest** | Backend rules and frontend state |

## How RAG solves the core problem

A normal chatbot doesn't know a company's rules, and when it doesn't know, it **makes answers up**. Fine-tuning a model on company documents is expensive and must be redone every time a document changes.

**Retrieval-Augmented Generation (RAG)** fixes this: the model is never asked to *remember* anything. It is given the right passages at question time and told to answer only from them.

1. **Ingest:** each uploaded document is split into overlapping chunks (about 1,000 characters, never crossing a page). Each chunk is turned into a vector with `nomic-embed-text` and stored in Qdrant with its file, page and access label.
2. **Retrieve:** the question is turned into a vector, and Qdrant returns the closest chunks the asker is allowed to use.
3. **Generate:** `llama3.2` gets those chunks as numbered sources and must answer only from them, citing each fact as `[1]`, `[2]`. If nothing relevant is found, InWiki says so instead of guessing.

```mermaid
flowchart LR
    subgraph Ingestion
        U[Upload file] --> E[Extract text<br/>per page]
        E --> C[Split into<br/>overlapping chunks]
        C --> M[Embed with<br/>nomic-embed-text]
        M --> Q[(Qdrant)]
    end
    subgraph Question
        A[Question] --> QE[Embed question]
        QE --> S[Vector search<br/>top 5 chunks]
        Q --> S
        S --> P[Prompt with<br/>numbered sources]
        P --> L[llama3.2<br/>via Ollama]
        L --> R[Streamed answer<br/>with citations]
    end
```

Updating knowledge is just uploading a new file, and every answer can be traced back to its source.

## Challenges I faced and how I solved them

- **The model invented answers.** In early tests it even copied a sample answer from its own prompt. → I removed the example, added a minimum similarity score, and gave two fixed replies: one for off-topic questions, one for "not in the documents".
- **Salary data could leak.** An employee could simply ask for a colleague's salary, and prompt instructions ("don't reveal salaries") can be talked around. → Each document is labelled **everyone**, **managers** or **one person**, and the filter runs **inside Qdrant**, so other people's passages never reach the model. Unlabelled passages match nothing, so it fails safe.
- **Employees shouldn't see source documents.** → The API strips sources and `[n]` citations from Members' answers. Because the answer is streamed, a small filter holds back a half-written `[1` until it can tell whether it is a citation.
- **Answers took several seconds.** → Answers stream token by token over Server-Sent Events, with "searching" and "writing" states, so the page responds instantly.
- **Large uploads blocked requests.** → Uploads return at once and a background worker processes a queue. I later found one failing file could stop the whole worker, and a file deleted mid-processing left vectors behind. Now each file is isolated, and leftovers are cleaned up on startup.
- **The vector database was open to the network.** Qdrant has no login, so anyone on the Wi-Fi could read every salary, bypassing all access rules. → Qdrant and Ollama now listen only on `127.0.0.1`; the app reaches them over Docker's internal network.
- **One user could overload the shared local model.** → A per-user limit (10 questions a minute, one answer at a time) with a live countdown in the UI. The built-in rate limiter reported wrong wait times, so I wrote a small exact one, tested with a fake clock.
- **Old sign-ins kept working after a role change.** → Each token carries a security stamp that is checked on every request; changing a role or password signs out old sessions.
- **Chats disappeared when switching pages.** → Chats are saved on the server, and an app-wide Angular signal store keeps an answer streaming even while you look at another page.

## Screenshots

| Employee (Member) view | Documents (Editors and Admins) |
|---|---|
| ![A Member gets their own salary without sources; a colleague's salary is not found.](screenshots/ask-member.png) | ![Documents marked Everyone, Editors and Admins, and Only Rahim Uddin.](screenshots/documents.png) |
| Own salary answered, no sources; a colleague's salary is not found | Each file is for everyone, managers, or one person |

<p align="center"><img src="screenshots/users.png" alt="The Users page with roles and job titles." width="70%"><br><em>Users (Admins): invite people and set their role</em></p>

> Screenshots use a made-up company with made-up people and documents.

## Features

- **Plain-language Q&A** with numbered citations `[1]`, streamed word by word.
- **Per-document access:** each file is for **Everyone**, **Editors and Admins**, or **one person**. Filtering happens inside the vector search, so no question can pull out passages the asker may not see.
- **Members see answers only:** the API strips citations, passages and file names for them.
- **Source viewer** for Editors and Admins: click a citation to see the exact passage, file and page.
- **No guessing:** fixed replies for off-topic questions and for questions the documents don't answer.
- **Follow-up questions** and **saved chats** per user (rename, delete, survive reloads).
- **Fair use:** 10 questions a minute and one answer at a time per person, with a live countdown.
- **Roles:** Member (ask), Editor (also manage documents), Admin (also manage users). Job titles are only labels.
- **Secure setup:** first Admin needs a one-time setup code; email invitations and password resets with expiring, single-use links.
- **Document management:** upload PDF, TXT and Markdown, track processing, retry failures, delete.

## Getting started

### Option 1: Docker Compose (everything in containers)

You need Docker Desktop.

```bash
docker compose up -d --build
```

Open **http://localhost:8080**. The API serves the built Angular app from the same address.

On the first visit InWiki asks for a **setup code**. It is printed in the server log on the first start:

```bash
docker compose logs web | grep "setup code"
```

To choose your own code instead, start with `INWIKI_SETUP_CODE=your-own-code docker compose up -d --build`. The code works only once: after the first Admin is created, it can't be used again. On the first start InWiki downloads the AI models (about 2.3 GB). A banner shows the progress.

> **Mac tip:** Docker on macOS can't use the GPU, so models run on the CPU and answers are slower. For faster answers, install [Ollama](https://ollama.com) natively and point InWiki at it:
>
> ```bash
> OLLAMA_URL=http://host.docker.internal:11434 docker compose up -d --build web qdrant
> ```

### Option 2: run the API and Angular separately (for development)

You need the .NET 10 SDK and Node.js 22 or later. Start Qdrant and Ollama in Docker (or use a native Ollama):

```bash
docker compose up -d qdrant ollama
```

Run the API (http://localhost:5044):

```bash
dotnet run --project src/InWiki.Api
```

In a second terminal, run the Angular dev server (http://localhost:4200). It forwards `/api` calls to the API through `proxy.conf.json`:

```bash
cd src/inwiki-client
npm install
npm start
```

Open **http://localhost:4200**. The setup code is printed in the API's terminal.

### Email (invitations and "forgot password")

InWiki sends email through your company's mail server (any SMTP server, such as Microsoft 365, Google Workspace, Amazon SES or your own). With Docker, create a `.env` file next to `docker-compose.yml` (it is ignored by git, so passwords stay out of the repository):

```bash
INWIKI_PUBLIC_URL=https://wiki.example.com
SMTP_HOST=smtp.example.com
SMTP_PORT=587
SMTP_USERNAME=inwiki@example.com
SMTP_PASSWORD=your-app-password
SMTP_FROM=InWiki <inwiki@example.com>
```

Then run `docker compose up -d`. `INWIKI_PUBLIC_URL` must be the address people use to open InWiki, because the links in emails point there.

Without a mail server InWiki still works: inviting someone shows a link to copy and send them yourself, and "forgot password" links are written to the server log (`docker compose logs web | grep "reset link"`). An Admin can also set a password on the Users page.

### Try it

1. On the first visit, enter the **setup code** and create the first account. It becomes an **Admin**.
2. Go to **Users** and invite people with a job title and a role: Member, Editor or Admin. They get an email (or you send them the link) to choose their password.
3. Go to **Documents** and upload a PDF, such as an employee handbook.
4. Wait until its status is **Ready**.
5. Go to **Ask** and ask a question about it. Click the numbers in the answer to see the sources.
6. Sign in as a Member: they see only **Ask** and their account page.

The Qdrant dashboard at http://localhost:6333/dashboard shows the stored chunks.

### Security note: Qdrant and Ollama stay on this computer

Docker Compose publishes Qdrant (`6333`, `6334`) and Ollama (`11434`) on `127.0.0.1` only, so they can be reached from this computer but not from the network. This matters: Qdrant has no login and stores the text of every document, so if it were open to the network, anyone on it could read salary sheets and personal letters directly, skipping InWiki's sign-in and access rules. The web app reaches both over Docker's internal network. Only the app's own port (`8080`) is open to others. Don't change these ports to `0.0.0.0` or remove the `127.0.0.1:` prefix.

## API

All routes except sign-in need a token in the `Authorization: Bearer …` header. **Editor** means editors and admins.

| Method | Route | What it does |
|---|---|---|
| `GET` | `/api/auth/setup` | Whether the first account still has to be created (no sign-in needed) |
| `POST` | `/api/auth/setup` | Create the first account as Admin. Needs the one-time setup code, and only works while there are no users |
| `POST` | `/api/auth/login` | Sign in with email and password. Returns a token (valid for 8 hours) and the user |
| `GET` | `/api/auth/me` | The signed-in user |
| `POST` | `/api/auth/password` | Change your own password. Returns a new token; other sessions are signed out |
| `POST` | `/api/auth/forgot-password` | Email a reset link. Always answers 204, whether or not the email has an account |
| `POST` | `/api/auth/password-link` | Check an invitation or reset link: who it is for |
| `POST` | `/api/auth/set-password` | Choose a password with an invitation or reset link, and sign in |
| `GET` | `/api/users` | **Admin:** list users |
| `POST` | `/api/users` | **Admin:** add a user with a role, job title and password |
| `POST` | `/api/users/invite` | **Admin:** add a user without a password and email them an invitation |
| `POST` | `/api/users/{id}/invite` | **Admin:** send a new invitation (the old link stops working) |
| `PUT` | `/api/users/{id}` | **Admin:** change someone's role and job title (not your own role) |
| `POST` | `/api/users/{id}/password` | **Admin:** set a new password for someone |
| `DELETE` | `/api/users/{id}` | **Admin:** remove a user (not yourself) |
| `GET` | `/api/status` | Whether the AI models are ready, and how many documents are ready |
| `GET` | `/api/documents` | **Editor:** list documents and their processing status |
| `POST` | `/api/documents` | **Editor:** upload files (multipart form: `files`, `visibility` = `Everyone`, `Managers` or `Person`, and `personId` for `Person`) |
| `PUT` | `/api/documents/{id}/access` | **Editor:** change who can use a document: `{ visibility, personId }` |
| `GET` | `/api/documents/people` | **Editor:** everyone with an account, to choose who a personal document is for |
| `POST` | `/api/documents/{id}/retry` | **Editor:** process a failed document again |
| `DELETE` | `/api/documents/{id}` | **Editor:** delete a document, its file and its vectors |
| `GET` | `/api/documents/{id}/file` | **Editor:** open the original file |
| `POST` | `/api/chat` | Ask a question, with `conversationId` to continue a chat or without it to start one. Streams Server-Sent Events: `conversation` (id and title), `sources`, then `token`s, then `done` (cited numbers) or `error`. The question and answer are saved |
| `GET` | `/api/conversations` | The signed-in user's chats, newest first |
| `GET` | `/api/conversations/{id}` | One of your chats, with its messages and sources |
| `PUT` | `/api/conversations/{id}` | Rename one of your chats |
| `DELETE` | `/api/conversations/{id}` | Delete one of your chats |

The OpenAPI description is at `/openapi/v1.json`.

## Configuration

Settings are in `src/InWiki.Api/appsettings.json`. Any of them can be overridden with environment variables, for example `InWiki__ChatModel=llama3.1`.

| Setting | Default | What it does |
|---|---|---|
| `OllamaUrl` | `http://localhost:11434` | Where Ollama runs |
| `ChatModel` | `llama3.2` | Model that writes answers |
| `EmbeddingModel` | `nomic-embed-text` | Model that turns text into vectors |
| `QdrantHost` / `QdrantPort` | `localhost` / `6334` | Qdrant gRPC endpoint |
| `ChunkSize` / `ChunkOverlap` | `1000` / `200` | Chunk length and overlap, in characters |
| `TopK` | `5` | Chunks sent to the model per question |
| `MinScore` | `0.5` | Minimum cosine similarity for a chunk to count |
| `OffTopicAnswer` | "This question doesn't seem to be related to HR. Please ask something HR can answer, …" | The reply when nothing in the documents is close to the question |
| `NotInDocumentsAnswer` | "I couldn't find the answer to that in the HR documents. Please contact HR directly …" | The reply when the question is on topic but the documents don't answer it |
| `ChatLimitPerMinute` | `10` | How many questions one person may ask a minute (greetings like "hi" don't count); `0` turns it off. Each person also gets one answer at a time. In Docker: `InWiki__ChatLimitPerMinute` |
| `DataPath` | `data` | Folder for uploaded files, the SQLite database and keys |
| `JwtKey` | empty | Secret for signing tokens (32+ characters). If empty, a random key is created once in `DataPath/jwt.key` |
| `TokenLifetimeHours` | `8` | How long a sign-in lasts |
| `SetupCode` | empty | One-time code to create the first Admin. If empty, a random one is printed in the log |
| `PublicUrl` | `http://localhost:8080` | The address people open InWiki at. Email links point here |
| `Smtp:Host` | empty | Mail server for invitations and resets. Email is off while this is empty |
| `Smtp:Port` | `587` | Mail server port |
| `Smtp:Username`, `Smtp:Password` | empty | Mail server sign-in, if it needs one |
| `Smtp:From` | Username | Sender, like `InWiki <inwiki@example.com>` |
| `Smtp:Security` | `Auto` | `Auto`, `StartTls`, `SslOnConnect` or `None` |

## Running the tests

```bash
dotnet test
```

```bash
cd src/inwiki-client && npm test -- --watch=false
```

## Roadmap

- [x] Sign-in with roles (Admin, Editor, Member) and secure first-time setup
- [x] Email invitations and "forgot password"
- [ ] Sign in with Microsoft or Google
- [x] Documents for everyone, for Editors and Admins, or for one person (filtered at the vector search)
- [ ] Documents visible only to certain departments
- [ ] Insights dashboard: most-asked questions and questions InWiki couldn't answer
- [ ] Answer feedback (helpful / not helpful)
- [ ] Hybrid search (keywords plus vectors) and re-ranking
- [ ] Word (.docx) support

## License

MIT
