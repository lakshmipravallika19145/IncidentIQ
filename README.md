IncidentIQ — Intelligent Incident Monitoring & Management Platform
IncidentIQ is a full-stack application monitoring and incident management platform designed to help engineering teams monitor service availability, detect failures, correlate dependent incidents, investigate application logs and accelerate troubleshooting through AI-assisted analysis.
![C#](https://img.shields.io/badge/C%23-.NET%2010-512BD4?logo=dotnet)
![React](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![TypeScript](https://img.shields.io/badge/TypeScript-5.9-3178C6?logo=typescript&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![Redis](https://img.shields.io/badge/Redis-7-DC382D?logo=redis&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)
Overview
Modern applications often consist of multiple interconnected services. A failure in one service can affect several others, making it difficult to identify the underlying cause using isolated logs and manual health checks.
IncidentIQ provides a centralized workspace for monitoring these services, managing incidents and investigating failures. It combines scheduled HTTP health checks, dependency-aware incident correlation, real-time notifications, structured log analysis and optional Groq-powered investigations.
Key features
The following features are implemented in the project source. End-to-end verification is tracked separately below.
Feature	Description
Service monitoring	Configurable HTTP health checks, intervals, timeouts, expected status codes and latency thresholds
Automated incident detection	Opens incidents when configured failure thresholds are reached and detects recovery
Dependency correlation	Links related incidents across dependent services and prevents dependency cycles
Incident management	Incident severity, assignment, workflow, root-cause information and event timelines
Real-time updates	SignalR-based monitoring events and in-app notifications
Log management	Single and batch log ingestion, API-key authentication, filtering and pattern analysis
AI-assisted investigation	Groq-generated Markdown investigations with rule-based fallback
Incident reports	Downloadable Markdown investigation reports
Analytics	Uptime, error rate, p95 latency, mean time to recovery (MTTR) and historical charts
Access control	JWT authentication, ASP.NET Core Identity, global roles and project-level permissions
Data retention	Configurable per-project retention and background cleanup
Demo laboratory	Bundled sample microservices for experimenting with failures and recovery
System architecture
```mermaid
flowchart TD
    U[Browser / React SPA] --> N[nginx :5173]
    N -->|REST API and SignalR| A[ASP.NET Core Web API :8080 internal]
    H[Host API access :8081] --> A
    A --> P[(PostgreSQL 17)]
    A --> R[(Redis 7)]
    A --> M[Monitoring Worker]
    A --> T[Retention Worker]
    A --> S[SignalR Live Hub]
    M --> D[Demo microservices :8090]
    M --> E[Registered HTTP services]
    A -->|Optional investigation| G[Groq API]
    S -->|Real-time events through nginx| U
    T --> P
```
The frontend communicates with the API through nginx using relative `/api` and `/hubs` paths. PostgreSQL stores persistent application data; Redis provides caching with an in-memory fallback when Redis is not configured. Background workers execute monitoring and retention jobs inside the API process.
Technology stack
Layer	Technologies
Backend	C#, ASP.NET Core Web API, .NET 10
Frontend	React 19, TypeScript, Vite 7, Tailwind CSS 4
Database	PostgreSQL 17, Entity Framework Core 10, Npgsql
Caching	Redis 7, distributed caching
Authentication	ASP.NET Core Identity, JWT
Real-time communication	SignalR
State and routing	TanStack React Query 5, React Router 7
Visualization	Recharts 3, React Flow 12
AI integration	Groq API
API documentation	Swagger / OpenAPI
Logging	Serilog
Testing	xUnit, SQLite in-memory
Infrastructure	Docker, Docker Compose, nginx
CI configuration	GitHub Actions
Project structure
```text
IncidentIQ/
├── backend/
│   ├── Controllers/       # REST endpoints
│   ├── Contracts/         # DTOs and validation
│   ├── Data/              # EF Core context and initialization
│   ├── Domain/            # Entities and enums
│   ├── Hubs/              # SignalR live hub
│   ├── Monitoring/        # Health checks, scheduling and retention
│   ├── Options/           # Typed configuration
│   ├── Security/          # JWT, project access and API keys
│   ├── Services/          # Incidents, analytics, logs and AI
│   ├── Program.cs
│   └── IncidentIQ.csproj
├── frontend/
│   ├── src/components/
│   ├── src/lib/
│   ├── src/pages/
│   ├── nginx.conf
│   └── package.json
├── demo-services/         # Node.js sample services
├── tests/                 # xUnit backend tests
├── .github/workflows/     # CI workflow
├── .env.example
├── .gitignore
├── docker-compose.yml
└── README.md
```
Getting started
Prerequisites
Git
Docker Desktop with Docker Compose (Linux containers; WSL 2 on Windows)
Internet access for downloading container images and dependencies
.NET, Node.js, PostgreSQL and Redis do not need to be installed separately when using the all-Docker setup.
1. Clone the repository
```powershell
git clone https://github.com/lakshmipravallika19145/IncidentIQ.git
cd IncidentIQ
```
2. Configure environment variables
In PowerShell:
```powershell
Copy-Item .env.example .env
```
Generate a random JWT signing secret:
```powershell
$bytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
[Convert]::ToBase64String($bytes)
$rng.Dispose()
```
Open `.env` and set the following values. Replace placeholders with your own credentials before starting the stack.
```dotenv
DB_PASSWORD=REPLACE_WITH_STRONG_DATABASE_PASSWORD
JWT_SECRET=REPLACE_WITH_GENERATED_SECRET
ADMIN_EMAIL=admin@example.com
ADMIN_PASSWORD=REPLACE_WITH_STRONG_ADMIN_PASSWORD
GROQ_API_KEY=
ALLOW_PRIVATE_TARGETS=true
DEMO_ENABLED=true
```
Variable	Purpose
`DB_PASSWORD`	PostgreSQL password
`JWT_SECRET`	JWT signing secret; at least 32 characters
`ADMIN_EMAIL`	Initial administrator email
`ADMIN_PASSWORD`	Initial administrator password; at least 10 characters with uppercase, lowercase, digit and symbol
`GROQ_API_KEY`	Optional key for AI investigations
`ALLOW_PRIVATE_TARGETS`	Enables monitoring private-network demo services; local development only
`DEMO_ENABLED`	Enables demo project creation
Never commit `.env`, real passwords, API keys or JWT secrets. Verify with `git check-ignore .env` before committing changes.
3. Build and start the application
```powershell
docker compose -p incidentiq config --quiet
docker compose -p incidentiq up --build -d
docker compose -p incidentiq ps
```
The stack contains five services: `api`, `frontend`, `db`, `redis` and `demo`.
4. Verify the installation
```powershell
curl.exe --max-time 15 http://localhost:8081/health
docker compose -p incidentiq exec db pg_isready -U incident -d incidentiq
docker compose -p incidentiq exec redis redis-cli ping
```
Expected results: `Healthy`, `accepting connections` and `PONG`, respectively.
5. Open the application
Component	Local URL
IncidentIQ dashboard	http://localhost:5173
Swagger API documentation	http://localhost:8081/swagger
Backend health endpoint	http://localhost:8081/health
Demo database service	http://localhost:8090/database/health
The API uses port 8080 internally and 8081 on the host. The frontend proxies API traffic within the Docker network. PostgreSQL and Redis are not published to the host by default.
Sign in using the administrator email and password configured in `.env`, then create a project or open the Demo lab.
Demo workflow
Sign in to the application.
Open Demo lab and create a demo project.
Select the project and open Services.
Observe the health checks of the four sample services.
Use the demo controls to simulate a service failure.
Inspect the resulting incidents, dependency relationships and notifications.
Run an investigation from an incident's detail page.
Restore the failing service and observe recovery.
The demo project is configured with a five-second health-check interval, three consecutive failures to mark a service down, and two successful checks for recovery. Actual timing depends on scheduling and response times.
```mermaid
flowchart TD
    O[Orders] --> A[Authentication]
    O --> P[Payment]
    A --> D[Database]
    P --> D
```
Arrows represent dependencies. For example, Orders depends on Authentication and Payment, which both depend on Database.
Monitoring and incident lifecycle
```mermaid
flowchart TD
    A[Scheduled or manual health check] --> B[Evaluate status and latency]
    B --> C{Failure threshold reached?}
    C -->|Yes| D[Open or update incident]
    C -->|No| E[Record result and update service status]
    D --> F[Correlate dependent incidents]
    F --> G[Notify project members]
    G --> H[Investigate and manage incident]
    H --> I{Recovery threshold reached?}
    I -->|Yes| J[Resolve incident]
    I -->|No| H
```
Slow successful responses can also result in a degraded service state. Monitoring results are stored for historical analytics.
Authentication and authorization
IncidentIQ uses ASP.NET Core Identity for password hashing and user management, and JWT bearer authentication for protected endpoints.
Scope	Roles
Global	Admin, Developer, Viewer
Project	Owner, Developer, Viewer
Self-registration is limited to Developer and Viewer roles. Project membership controls access to project resources. Log ingestion uses a separate revocable, hashed API key mechanism. SignalR subscriptions are subject to project access checks.
API overview
Method	Endpoint	Purpose
GET	`/health`	Application database health
POST	`/api/auth/register`	Register a user
POST	`/api/auth/login`	Authenticate and obtain JWT
GET	`/api/auth/me`	Current user details
POST	`/api/demo/seed`	Create sample project
POST	`/api/ingest/logs`	Ingest logs using `X-API-Key`
GET	`/api/admin/users`	Admin user listing
PUT	`/api/admin/users/{userId}/role`	Change a user's global role
Additional project, service, incident, log, analytics and notification endpoints are available through Swagger at http://localhost:8081/swagger. The table is a selected overview, not an exhaustive API reference.
AI-assisted incident investigation
Groq is an optional integration for generating investigations using evidence such as recent health checks, redacted application logs, related incidents and upstream service states.
Create an API key at Groq Console.
Set `GROQ_API_KEY` in `.env`.
Apply the changed configuration:
```powershell
docker compose -p incidentiq up -d api
```
Open an incident and select Run AI investigation.
The configured model in the original project is `llama-3.3-70b-versatile`. Model availability and provider limits may change; check the Groq documentation. If the key is absent or the API fails, IncidentIQ is designed to generate a rule-based investigation instead.
Evidence redaction is best-effort. Do not submit confidential production logs without reviewing the data-handling policy.
Database design
Entities	Responsibility
ASP.NET Identity tables	Users, roles and authentication data
Projects, ProjectMembers	Project ownership and membership
Services, Dependencies	Monitored services and dependency relationships
HealthChecks	Historical HTTP probe results
Incidents, IncidentEvents, IncidentReports	Incident lifecycle, timeline and investigations
Logs	Application log entries
ApiKeys	Hashed ingestion credentials
Notifications	User notifications
AuditLogs	Recorded project actions
The current development setup initializes the schema automatically using EF Core `EnsureCreated` when migrations are absent. Formal EF Core migrations should be introduced before production deployment. Existing development databases created with `EnsureCreated` require a deliberate migration strategy.
Testing and verification
Local verification reported on 12 December 2026:
Check	Status
Backend Docker build and .NET compilation	Passed
Frontend production build	Passed
Docker Compose startup	All five containers running
PostgreSQL and Redis container health	Passed
API health endpoint on port 8081	Returned `Healthy`
Administrator account initialization	Confirmed in startup logs
Monitoring worker startup	Confirmed in startup logs
Administrator login and dashboard rendering	Passed
Demo workflow, incidents, log ingestion and AI reports	End-to-end testing pending
SignalR real-time connection	Pending verification after project selection
xUnit test suite	Passed (58/58)
Dependency security remediation	Pending

## Automated Testing Results

| Metric | Result |
|--------|--------|
| Testing Framework | xUnit |
| Total Tests | 58 |
| Passed | 58 |
| Failed | 0 |
| Skipped | 0 |
| Test Success Rate | 100% |
| Backend Compilation | Successful |
| Frontend Build | Successful |
| Docker Deployment | Successful locally |

Run backend automated tests
With the .NET 10 SDK installed, run from the repository root:
```powershell
dotnet restore tests/IncidentIQ.Tests.csproj
dotnet test tests/IncidentIQ.Tests.csproj
```
Check frontend locally
With Node.js 22 and npm installed:
```powershell
cd frontend
npm ci
npm run build
```
The repository includes a GitHub Actions CI configuration. A passing remote CI run has not yet been verified.
Common development commands
```powershell
# Container status
docker compose -p incidentiq ps

# Backend logs
docker compose -p incidentiq logs --tail=100 api

# Database tables
docker compose -p incidentiq exec db psql -U incident -d incidentiq -c '\dt'

# Rebuild after source changes
docker compose -p incidentiq up --build -d

# Stop while preserving database data
docker compose -p incidentiq down

# Start again
docker compose -p incidentiq up -d
```
Do not use `docker compose down -v` unless you intentionally want to delete the development database volume.
Troubleshooting
Issue	Suggested action
Docker cannot bind host port 8080	Use the corrected mapping `127.0.0.1:8081:8080` in Compose
API is not responding	Check container status and API logs; use host port 8081
JWT configuration error	Generate a secret of at least 32 characters and update `.env`
Login fails	Check the configured credentials and administrator initialization logs
Dashboard has no projects	Create a project or use Demo lab
AI report falls back to rules	Check Groq configuration, model availability and API logs
Offline real-time indicator	Select a project and verify the SignalR connection
Security and production readiness
IncidentIQ includes role-based authorization, project access checks, JWT authentication, hashed ingestion keys, rate limiting, URL target validation and best-effort secret redaction. These are implemented controls, not a completed security audit.
Before deploying publicly:
Resolve the NuGet vulnerability warnings identified during the local build (`NU1902` and `NU1903`) and rerun tests.
Disable demo mode and unrestricted private-network monitoring.
Configure HTTPS, secure secret storage and trusted reverse-proxy forwarded headers.
Review data-protection key persistence and encryption.
Introduce EF Core migrations and a database backup strategy.
Review Swagger exposure, token storage and token revocation requirements.
Complete end-to-end functional, authorization and security testing.
Future enhancements
Email, Slack or webhook notifications.
Refresh-token support and improved session management.
Automated frontend and end-to-end tests.
Interactive dependency graph editing.
SignalR scale-out using a Redis backplane.
Additional observability integrations and production deployment hardening.
Author
K. Lakshmi Pravallika  
GitHub: lakshmipravallika19145
---
IncidentIQ is currently a locally running development project. Successful startup does not imply that all implemented features have passed functional testing or that the application is production-ready.