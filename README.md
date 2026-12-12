# InWiki

**InWiki is an AI-powered internal wiki.** Upload your company's documents (handbooks, policies, guides), then ask questions in plain language. InWiki answers **only from those documents** and shows the exact passage each answer came from.

It uses **Retrieval-Augmented Generation (RAG)**. It runs fully locally with free, open models, so no data leaves your machine.

Built with an **ASP.NET Core 10 Web API**, an **Angular 22** frontend, **Qdrant**, **Ollama**, **EF Core** and **Docker**.

## Features

- **Ask questions in plain language** and get short answers with numbered citations like `[1]`.
- **Source viewer:** click a citation to see the exact passage, the file and page. Editors and admins can also open the original document.
- **No guessing:** if nothing relevant is found, InWiki says so instead of making up an answer.
- **Follow-up questions:** the conversation history is used, so "and for part-time staff?" works.
- **Streaming answers** that appear word by word, sent from the API as Server-Sent Events.
- **Sign-in with roles:** what someone can do is set by their role, not their job title:

  | Role | Can do |
  |---|---|
  | **Member** | Ask questions. Sees the cited passages, but not the Documents page or whole files |
  | **Editor** | Also upload and manage documents (for example HR or team leads) |
  | **Admin** | Also add people, set roles and job titles, and reset passwords (for example IT) |

  A job title such as "CEO" or "HR Manager" is only a label, so a CEO can be a Member.
- **Secure first-time setup:** the first Admin can only be created with a one-time setup code from the server log, so nobody else can claim a fresh installation.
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

## Tech stack

| Part | Technology |
|---|---|
| Frontend | Angular 22 (standalone components, signals, lazy-loaded routes) |
| Backend | ASP.NET Core 10 minimal Web API, CQRS with a small in-house dispatcher, Server-Sent Events, OpenAPI, background services, `System.Threading.Channels` |
| Auth | JWT bearer tokens, role-based authorization policies, ASP.NET Core Identity password hashing, rate-limited sign-in |
| AI abstractions | `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`) |
| LLM and embeddings | Ollama running `llama3.2` and `nomic-embed-text` |
| Vector database | Qdrant (cosine similarity, payload index) |
| Metadata | EF Core with SQLite and migrations |
| PDF text extraction | PdfPig |
| Tests | xUnit (backend), Vitest (frontend) |
| Deployment | Docker and Docker Compose |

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

### Try it

1. On the first visit, enter the **setup code** and create the first account. It becomes an **Admin**.
2. Go to **Users** and add people with a job title and a role: Member, Editor or Admin. Give them their password.
3. Go to **Documents** and upload a PDF, such as an employee handbook.
4. Wait until its status is **Ready**.
5. Go to **Ask** and ask a question about it. Click the numbers in the answer to see the sources.
6. Sign in as a Member: they see only **Ask** and their account page.

The Qdrant dashboard at http://localhost:6333/dashboard shows the stored chunks.

## API

All routes except sign-in need a token in the `Authorization: Bearer …` header. **Editor** means editors and admins.

| Method | Route | What it does |
|---|---|---|
| `GET` | `/api/auth/setup` | Whether the first account still has to be created (no sign-in needed) |
| `POST` | `/api/auth/setup` | Create the first account as Admin. Needs the one-time setup code, and only works while there are no users |
| `POST` | `/api/auth/login` | Sign in with email and password. Returns a token (valid for 8 hours) and the user |
| `GET` | `/api/auth/me` | The signed-in user |
| `POST` | `/api/auth/password` | Change your own password |
| `GET` | `/api/users` | **Admin:** list users |
| `POST` | `/api/users` | **Admin:** add a user with a role, job title and password |
| `PUT` | `/api/users/{id}` | **Admin:** change someone's role and job title (not your own role) |
| `POST` | `/api/users/{id}/password` | **Admin:** set a new password for someone |
| `DELETE` | `/api/users/{id}` | **Admin:** remove a user (not yourself) |
| `GET` | `/api/status` | Whether the AI models are ready, and how many documents are ready |
| `GET` | `/api/documents` | **Editor:** list documents and their processing status |
| `POST` | `/api/documents` | **Editor:** upload files (multipart form, field `files`) |
| `POST` | `/api/documents/{id}/retry` | **Editor:** process a failed document again |
| `DELETE` | `/api/documents/{id}` | **Editor:** delete a document, its file and its vectors |
| `GET` | `/api/documents/{id}/file` | **Editor:** open the original file |
| `POST` | `/api/chat` | Ask a question. Streams Server-Sent Events: `sources`, then `token`s, then `done` (cited numbers) or `error` |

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
| `DataPath` | `data` | Folder for uploaded files, the SQLite database and keys |
| `JwtKey` | empty | Secret for signing tokens (32+ characters). If empty, a random key is created once in `DataPath/jwt.key` |
| `TokenLifetimeHours` | `8` | How long a sign-in lasts |
| `SetupCode` | empty | One-time code to create the first Admin. If empty, a random one is printed in the log |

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
    Chat/               Prompt building, answer parsing, RAG chat service
  InWiki.Application/   CQRS use cases, between the API and Core
    Messaging/          Command and query interfaces, dispatcher, Result, logging and validation behaviors
    Users/              Commands and queries for setup, sign-in and accounts; setup code
    Documents/          Commands and queries for uploads; the ingestion queue
    Chat/               The streamed AskQuestion query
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
- [ ] Email invitations and "forgot password"
- [ ] Sign in with Microsoft or Google
- [ ] Documents visible only to certain departments (filtered at the vector search)
- [ ] Insights dashboard: most-asked questions and questions InWiki couldn't answer
- [ ] Answer feedback (helpful / not helpful)
- [ ] Hybrid search (keywords plus vectors) and re-ranking
- [ ] Word (.docx) support

## License

MIT
