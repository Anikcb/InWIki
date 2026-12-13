# InWiki

**An AI-powered internal wiki for companies.** Employees ask questions in plain language ("How many days of leave do I get?", "What is my salary?") and get answers **only from the company's own documents**, and only from the documents they are allowed to see. Everything runs locally, so no company data goes to an outside AI service.

![An Admin asks about annual leave. The answer cites source 1, and the side panel shows the handbook passage it came from.](screenshots/ask-admin.png)

## Tech stack

| Layer | Technology | What it does here |
|---|---|---|
| Frontend | **Angular 22**, TypeScript, signals | Chat, document upload and user management as a single-page app |
| Backend | **ASP.NET Core 10** minimal API, **CQRS** | Every rule is enforced here; each feature is a small, testable command or query |
| AI | **Ollama** running **llama3.2** + **nomic-embed-text**, **Microsoft.Extensions.AI** | Local language model writes answers; embedding model turns text into vectors |
| Search | **Qdrant** vector database | Finds passages by meaning, filtered by who may see them |
| Data | **EF Core** + **SQLite** | Users, roles, documents and saved chats, with migrations |
| Auth | **JWT**, role-based policies (RBAC), Identity password hashing | Sign-in and three roles: Member, Editor, Admin |
| Real-time | **Server-Sent Events** | Answers stream word by word |
| Background | **BackgroundService** + **Channels** | Uploads are processed in a queue without blocking |
| Other | **PdfPig** (PDF text), **MailKit** (email invites) | Page-aware PDF reading; invitation and reset emails |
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

- **Ask questions in plain language** and get short answers with numbered citations like `[1]`.
- **Source viewer (Editors and Admins):** click a citation to see the exact passage, the file and page, and open the original document. This lets the people who manage documents check the answers.
- **A wall around documents for Members:** Members get the answer only, with no citations, passages or file names. The API itself leaves these out for Members (in the live answer and in saved chats), so they can't be reached by calling it directly either. The answer text itself comes from the documents a person may use, which is what document access (below) controls.
- **Who can use each document:** every upload is marked for **Everyone** (handbooks, policies), **Editors and Admins** (salary sheets, staff lists) or **one person** (their contract or salary letter), and it can be changed later. Each question searches only the documents its asker may use. The filter runs inside the vector database, so other passages never reach the model and no wording of a question can get them out. A Member asking "What is my salary?" finds only their own letter; asking about someone else's finds nothing. Personal documents are only for their person: not even Admins get answers from someone else's.
- **No guessing:** InWiki never makes up an answer. If a question has nothing to do with the documents ("write me a poem"), it says the question doesn't seem to be related to HR and asks for something HR can answer. If it is on topic but the documents don't cover it, it says so and suggests contacting HR. Both replies can be changed in the settings (`OffTopicAnswer`, `NotInDocumentsAnswer`).
- **Fair use of the AI model:** each person can ask up to 10 questions a minute and get one answer at a time, so nobody can slow it down for everyone else. When only a few questions are left, a note under the chat says so; anyone over the limit sees a countdown, and their question stays in the box to send when it ends.
- **Small talk:** greetings ("hi", "good morning"), thanks, goodbyes and questions like "what can you do?" get a friendly reply that uses the person's first name, instantly and without a search. "Hi, where do I park?" is still answered from the documents.
- **Follow-up questions:** the conversation history is used, so "and for part-time staff?" works.
- **Saved chats:** each person has their own list of chats, private to them. Start a **New chat** at any time, go back to an older one, rename or delete it. Chats are saved on the server, so they survive leaving the page, a reload or another device, and an answer keeps coming in while you look at Documents.
- **Streaming answers** that appear word by word, sent from the API as Server-Sent Events.
- **Sign-in with roles:** what someone can do is set by their role, not their job title:

  | Role | Can do |
  |---|---|
  | **Member** | Ask questions and get answers only: no citations, passages, file names, Documents page or files |
  | **Editor** | Also upload and manage documents (for example HR or team leads) |
  | **Admin** | Also add people, set roles and job titles, and reset passwords (for example IT) |

  A job title such as "CEO" or "HR Manager" is only a label, so a CEO can be a Member.
- **Secure first-time setup:** the first Admin can only be created with a one-time setup code from the server log, so nobody else can claim a fresh installation.
- **Email invitations:** an Admin invites people by email, and they choose their own password, so nobody else ever knows it. Without a mail server, the Admin gets the invitation link to pass on.
- **Forgot password:** people get a reset link by email. Links work once, expire (7 days for invitations, 1 hour for resets), and only their hash is stored. A new password signs out the account's other sessions.
- **Document management:** upload PDF, TXT and Markdown files, follow their processing status, retry failures and delete documents.
- **Background ingestion:** uploads return immediately while a worker chunks and embeds them.
- **One-command setup** with Docker Compose. The AI models download automatically on first start.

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

## Backend architecture (CQRS)

The backend separates **commands** (they change data) from **queries** (they only read). Every use case is one small message with one handler:

| Commands (write) | Queries (read) |
|---|---|
| `SetUpFirstAdmin`, `SignIn`, `CreateUser`, `UpdateUser`, `ResetPassword`, `ChangeOwnPassword`, `DeleteUser` | `GetSetupStatus`, `GetUser`, `ListUsers` |
| `UploadDocument`, `RetryDocument`, `DeleteDocument` | `ListDocuments`, `GetDocumentFile`, `GetStatus`, `AskQuestion` (streamed) |

A request goes through these layers:

```
HTTP endpoint  ->  ISender (dispatcher)  ->  LoggingBehavior  ->  ValidationBehavior  ->  Handler  ->  SQLite / Qdrant / Ollama
     ^                                                                                       |
     +------------------- Result<T> or Error, mapped to 200 / 400 / 401 / 404 / 409 <---------+
```

- **Endpoints** (`InWiki.Api/Endpoints`) only translate HTTP into a command or query and the result back into HTTP. They contain no business rules.
- **The dispatcher** (`ISender`) finds the one handler for a message in the DI container, and runs it inside the **pipeline behaviors**: logging (with timing and the reason for failures) and validation.
- **Validators** check input before the handler runs, so handlers only see valid requests.
- **Handlers** hold the rules. Commands load and save entities. Queries read only the columns they need, straight into response records, with no change tracking.
- **Expected failures** are returned as `Result` with an `Error` kind, not thrown. Exceptions are only for real faults.
- **Adding a use case:** create one file in `InWiki.Application/<Feature>/Commands` or `Queries` with the message, its validator and its handler. It is registered automatically, and a test fails if any message has no handler.

## Project structure

```
src/
  InWiki.Core/          RAG logic, independent of the UI
    Documents/          Document entity, EF Core context and migrations, file storage
    Users/              User entity and roles
    Ingestion/          Text extraction, chunking, ingestion pipeline
    Retrieval/          Embeddings and the Qdrant vector store
    Chat/               Saved chats; prompt building, answer parsing, RAG chat service
  InWiki.Application/   CQRS use cases, between the API and Core
    Messaging/          Command and query interfaces, dispatcher, Result, logging and validation behaviors
    Users/              Commands and queries for setup, sign-in and accounts; setup code
    Documents/          Commands and queries for uploads; the ingestion queue
    Chat/               Chat turns, saving answers, the chat list; the streamed AskQuestion query
    Status/             AI model status and the status query
  InWiki.Api/           ASP.NET Core Web API
    Endpoints/          HTTP endpoints that send commands and queries, and map results to HTTP
    Services/           Sign-in tokens, background ingestion worker, model setup
  inwiki-client/        Angular frontend
    src/app/core/       API, auth (service, interceptor, guards), streaming chat, citation parser
    src/app/pages/      Sign-in, Ask, Documents, Users and Account pages
tests/
  InWiki.Tests/         Tests for the dispatcher, user handlers (on a temporary SQLite database), setup code, chunking, prompts and citations
```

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
