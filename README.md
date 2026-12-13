# InWiki

**InWiki is an AI-powered internal wiki.** Upload your company's documents (handbooks, policies, salary letters), then ask questions in plain language. InWiki answers **only from those documents**, and each person gets answers only from the documents they are allowed to see.

It uses **Retrieval-Augmented Generation (RAG)** and runs fully on your own machine with free, open AI models, so no company data is sent to an outside AI service.

Built with **ASP.NET Core 10**, **Angular 22**, **Qdrant**, **Ollama**, **EF Core** and **Docker**.

![An Admin asks about annual leave. The answer cites source 1, and the side panel shows the handbook passage it came from.](screenshots/ask-admin.png)

## What problem it solves

In most companies the answers people need are buried in long documents: "How many days of leave do I get?", "Can I work from home?", "What is my salary?". People either search through PDFs or ask HR, and HR answers the same questions again and again.

A general AI chatbot doesn't fix this. It doesn't know the company's rules, it can make answers up, and sending internal documents to an outside AI service is often not allowed. It also has no idea who is asking, so it can't keep a salary sheet away from the wrong person.

InWiki solves these problems:

| Problem | How InWiki solves it |
|---|---|
| Answers are hidden in long documents | Ask in plain language and get a short answer in seconds |
| AI chatbots make things up | Answers come only from the uploaded documents. If they don't cover a question, InWiki says so instead of guessing |
| You can't check where an answer came from | Every fact is numbered; Editors and Admins click the number to see the exact passage and open the file |
| Company data must not leave the company | The AI models run locally with Ollama. Nothing is sent to an outside service |
| Salaries and personal letters must stay private | Each document is for **everyone**, **Editors and Admins**, or **one person**. Searches only ever look at documents the asker may use |
| Employees shouldn't see the documents behind answers | Members get the answer only: no sources, passages or file names |
| Managing who can use it | Admins invite people by email and give each a role: Member, Editor or Admin |

## Screenshots

**A Member (employee) asks.** Rahim gets his own salary from his personal salary letter, but no sources or file names. Asking for a colleague's salary finds nothing, because that document isn't his. Greetings get a friendly reply using his first name.

![A Member's chat: a greeting, their own salary answered without sources, and a colleague's salary not found.](screenshots/ask-member.png)

**Documents (Editors and Admins).** First choose who can get answers from the files, then drop them in. Each document shows who can use it, and it can be changed at any time.

![The Documents page: an upload area with a "who can use it" choice, and a table of documents marked Everyone, Editors and Admins, and Only Rahim Uddin.](screenshots/documents.png)

**Users (Admins).** Invite people with a job title and a role. The role decides what they can do; the job title is only a label.

![The Users page: a form to add a user with a role, and a list of people with their job titles and roles.](screenshots/users.png)

> The screenshots use a made-up company, "Brightline Software", with made-up people and documents.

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

## How it works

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

1. **Ingestion:** text is extracted page by page (PdfPig for PDFs). It is split into chunks of about 1,000 characters with 200 characters of overlap. Chunks break between words and never cross a page, so every chunk can cite a page. Each chunk is embedded and stored in Qdrant with its file name and page number.
2. **Retrieval:** the question is embedded with the same model, and Qdrant returns the most similar chunks above a minimum similarity score.
3. **Generation:** the chunks go to the LLM as numbered sources, with instructions to answer only from them and cite each fact. The UI turns `[n]` into clickable buttons that open the source.

## Tech stack, and why each part was chosen

| Technology | The problem it solves in InWiki |
|---|---|
| **Angular 22** | A fast, single-page app for chatting, uploading and managing users |
| **ASP.NET Core 10 Web API** | A secure, fast backend that streams answers and enforces every rule |
| **CQRS** (in-house dispatcher) | Keeps each feature's rules in one small, testable place |
| **Server-Sent Events** | Answers appear word by word instead of after a long wait |
| **JWT, role policies, Identity password hashing** | Sign-in, and making sure each person can only do what their role allows |
| **Ollama** with **llama3.2** and **nomic-embed-text** | Runs the AI models locally, so documents never leave the machine, at no cost |
| **Microsoft.Extensions.AI** | Lets the AI provider be swapped without rewriting the app |
| **Qdrant** | Finds the passages that match a question by meaning, filtered by who may see them |
| **EF Core with SQLite** | Stores users, documents and chats in one file, with no database server to run |
| **PdfPig** | Reads the text of PDFs page by page, so answers can cite the page |
| **BackgroundService and Channels** | Processes uploads in the background, so the upload returns immediately |
| **MailKit** | Sends invitation and password-reset emails through any company mail server |
| **Docker Compose** | Starts the whole app, the vector database and the AI models with one command |
| **xUnit and Vitest** | Automated tests for the backend and the frontend |

### Frontend: Angular 22

- **Problem:** people need a quick, app-like page to chat, see sources, upload files and manage users, without page reloads.
- **How it's used:** standalone components, **signals** for state and zoneless change detection. Pages load lazily, so the sign-in page downloads only what it needs. A single `ChatStore` keeps open chats alive while you visit other pages, so a streaming answer isn't lost. Route guards hide pages a role can't use.
- **Why:** Angular is a complete framework (routing, forms, HTTP and testing built in) with strong typing through TypeScript, which suits a business app with several roles and screens. Signals keep the streaming chat simple and fast.

### Backend: ASP.NET Core 10 minimal API

- **Problem:** something has to check every request, run the AI pipeline, stream answers and keep the data safe.
- **How it's used:** minimal API endpoints grouped by area (auth, users, documents, chat), OpenAPI for documentation, and the built-in rate limiter on sign-in.
- **Why:** it is fast, cross-platform and has security (authentication, authorization, rate limiting) built in. Every rule is enforced **here, not in the browser**. For example, sources are removed from a Member's answer by the API itself, so they can't be reached by calling the API directly.

### CQRS with a small in-house dispatcher

- **Problem:** as features grow, endpoints fill up with validation, database and business code that is hard to test.
- **How it's used:** each action is a command (it changes something, like "upload document") or a query (it reads, like "list my chats"), with its own handler and validator in `InWiki.Application`. Handlers return a `Result` that endpoints turn into the right HTTP response. Logging and validation run around every handler.
- **Why:** each rule lives in one small class that can be tested without a web server. It is written in-house (a few small files) instead of using MediatR, to keep dependencies and licensing simple.

### Streaming answers: Server-Sent Events

- **Problem:** a local AI model can take several seconds to write an answer, and staring at an empty screen feels broken.
- **How it's used:** `POST /api/chat` streams events: the chat id, the sources, then each piece of text as it is written, then the cited numbers. The page shows "Searching your documents…", then the text as it arrives.
- **Why:** SSE is plain HTTP and is built into ASP.NET Core 10. It is simpler than WebSockets, because the data only flows one way.

### Sign-in and roles: JWT, policies and password hashing

- **Problem:** only staff may use InWiki, and what they may do depends on their role.
- **How it's used:** after sign-in the API issues a JWT that holds the person's id, name and role. Policies such as `ManageDocuments` and `ManageUsers` protect endpoints. Passwords are hashed with ASP.NET Core Identity's hasher. A per-user security stamp means that changing a password or role signs out old sessions. Invitations and reset links work once, expire, and are stored only as hashes.
- **Why:** these are standard, well-tested building blocks, with no external identity service needed. Role-based access control (RBAC) maps directly to how companies work: employees, HR and IT.

### The AI: Ollama, llama3.2 and nomic-embed-text

- **Problem:** InWiki needs a language model to write answers and an embedding model to understand meaning, but company documents (salaries!) must not be sent to an outside AI service.
- **How it's used:** Ollama runs both models locally. `nomic-embed-text` turns each passage and each question into a vector (a list of numbers that captures meaning). `llama3.2` writes the answer from the numbered passages it is given, under strict instructions to use only them and cite them.
- **Why:** it is private (nothing leaves the machine), free, and needs no API key. The models are small enough to run on a laptop and download automatically on first start.

### Microsoft.Extensions.AI

- **Problem:** tying the code to one AI provider would make a later switch (to a bigger local model, or Azure OpenAI) a rewrite.
- **How it's used:** the app talks only to the standard `IChatClient` and `IEmbeddingGenerator` interfaces. Ollama is plugged in behind them through OllamaSharp.
- **Why:** it is Microsoft's standard AI abstraction for .NET, so changing provider is a configuration change, and tests can use fakes.

### Vector database: Qdrant

- **Problem:** a keyword search misses questions worded differently from the document ("time off" vs "annual leave"). It also can't search only the documents a person may see.
- **How it's used:** every passage is stored with its vector and labels: file name, page, and **who can use it**. A question is turned into a vector and Qdrant returns the closest passages. A **filter runs inside Qdrant** (everyone, or managers for Editors and Admins, or this person only), so other people's passages never reach the AI model. Unlabelled passages match nothing, so a mistake fails safe.
- **Why:** it is fast, open source, runs in one Docker container, and its payload filtering is exactly what document-level privacy needs. It is kept reachable only from this computer, because it has no login of its own.

### Database: EF Core with SQLite

- **Problem:** users, roles, documents, who can use them, and saved chats need to be stored reliably.
- **How it's used:** EF Core maps the C# classes to tables and applies migrations on startup. SQLite keeps everything in one file in a Docker volume.
- **Why:** there is no database server to install or manage, which is right for a self-hosted internal tool. Because EF Core is used, moving to SQL Server or PostgreSQL later is mostly a configuration change.

### Reading documents: PdfPig

- **Problem:** text has to be pulled out of PDFs to be searched, and answers should say which page they come from.
- **How it's used:** text is extracted page by page, then split into overlapping chunks that never cross a page, so every chunk knows its page.
- **Why:** it is pure .NET (no native tools to install) and open source.

### Background processing: BackgroundService and Channels

- **Problem:** turning a large document into vectors can take minutes, and an upload shouldn't wait that long.
- **How it's used:** the upload saves the file and returns immediately. A background worker takes documents from a `Channel` queue one at a time, and the page shows Queued, Processing, Ready or Failed. On startup the worker picks up unfinished documents, relabels access, and removes passages of deleted documents. One failing document can't stop the others.
- **Why:** both are built into .NET, so there is no separate job server or message queue to run.

### Email: MailKit

- **Problem:** people need invitations and password-reset links, and only they should know their password.
- **How it's used:** emails are sent through any SMTP server (Microsoft 365, Google Workspace, Amazon SES, …) from a background queue. Without a mail server, the Admin gets the link to pass on instead.
- **Why:** MailKit is the standard, recommended SMTP library for .NET.

### Deployment: Docker and Docker Compose

- **Problem:** the app needs the API, the web page, Qdrant and Ollama running together, set up the same way on every machine.
- **How it's used:** a multi-stage `Dockerfile` builds the Angular app and the API into one small image, and the API serves the page. `docker-compose.yml` adds Qdrant and Ollama with volumes for data and models.
- **Why:** `docker compose up` is all anyone needs to run it. Data survives restarts, and only the app's own port is open to the network.

### Tests: xUnit and Vitest

- **Problem:** rules like "a Member never sees someone else's salary" must keep working as the code changes.
- **How it's used:** xUnit tests the backend handlers, access rules, prompt building and limits; Vitest tests the Angular store and services.
- **Why:** they are the standard test tools for .NET and for modern Angular.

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
