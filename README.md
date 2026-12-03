# BuildPro

## B2B Construction Procurement and Material Supply Management Platform

BuildPro is a software platform designed to manage the procurement and supply of construction materials between construction companies, site engineers, procurement teams, and suppliers.

The system will provide both a Web Application and a Mobile Application connected to a shared Backend and Database.

## Secure Docker local environment

The [Docker runbook](docs/implementation/DOCKER_LOCAL_DEPLOYMENT.md) provides an additional isolated PostgreSQL 18 + .NET 10 + production React/Nginx stack. The only default host listener is [HTTPS localhost:8443](https://localhost:8443); both proxy hops verify TLS. Web retains HttpOnly cookies/CSRF, and native Flutter connects to the same endpoint with its existing opaque Bearer flow. Docker is optional packaging, not a university requirement.

From the repository root, with Docker Compose v2, Python 3 and OpenSSL:

```sh
python3 scripts/docker/stack.py prepare
# Trust the generated public CA using the runbook; never share private keys.
python3 scripts/docker/stack.py config
python3 scripts/docker/stack.py build
python3 scripts/docker/stack.py db-up
python3 scripts/docker/stack.py migrate
python3 scripts/docker/stack.py seed-demo
python3 scripts/docker/stack.py up
python3 scripts/docker/stack.py health
# Stop later without deleting persistent data or Data Protection keys:
python3 scripts/docker/stack.py down
```

Use only the generated synthetic account locally; no secrets enter Git/images/Vite. Migrations and demo provisioning are explicit guarded operations against the stack's owned disposable database, never `buildpro_dev`. See [actual verification and limitations](docs/implementation/DOCKER_INFRASTRUCTURE_REPORT.md), including the separate Android gate. The older foundation HTTP examples below are health/scaffold history; authenticated browser/mobile use requires trusted HTTPS per the [session contract](docs/architecture/AUTHENTICATION_SESSION_CONTRACT.md).

For a multi-role graduation scenario and release validation, use the [graduation integration runbook](docs/implementation/GRADUATION_RELEASE.md).

## Step 5 Development Foundation

The repository now uses a single monorepo for one ASP.NET Core backend, a React web client, and an Android-first Flutter client. This foundation intentionally implements infrastructure and connectivity only; it does not invent unresolved business workflows, authentication, or database schema.

### Confirmed stack

| Layer | Technology |
|---|---|
| Backend | C# / ASP.NET Core Web API / .NET 10 |
| Architecture | Modular monolith with layered projects |
| Web | React + JavaScript + Vite |
| Mobile | Flutter + Dart, Android-first |
| Data | PostgreSQL 18 through EF Core and Npgsql |
| API | REST / JSON under `/api/v1`, generated OpenAPI |
| Tests and CI | xUnit, Node smoke tests, Flutter tests, GitHub Actions |

### Monorepo layout

```text
backend/   .NET solution, API, Application, Domain, Infrastructure, tests
web/       React/Vite application and public browser configuration
mobile/    Flutter application and Android platform project
docs/      Requirements, design, architecture, UI, and implementation records
scripts/   Windows-friendly setup, run, health, and verification commands
.github/   Initial CI workflow
```

The backend dependency direction is `Api -> Application`, `Api -> Infrastructure`, `Infrastructure -> Application + Domain`, and `Application -> Domain`. Domain has no project dependency. Web and Mobile call the API only.

### Prerequisites

- .NET SDK 10.0.402 or a compatible 10.0 patch
- Node.js 24 and npm
- Flutter 3.47.7 / Dart 3.13.5 with the Android SDK
- PostgreSQL 18

The existing local development database is `buildpro_dev` at `127.0.0.1:5433`. Do not drop or recreate it for foundation setup.

### Initial setup

```powershell
./scripts/setup.ps1
```

Configure the backend connection securely with .NET User Secrets. Replace placeholders locally and never commit the real value:

```powershell
dotnet user-secrets set "ConnectionStrings:BuildPro" "Host=127.0.0.1;Port=5433;Database=buildpro_dev;Username=YOUR_USER;Password=YOUR_PASSWORD" --project backend/src/BuildPro.Api
```

The API and general health endpoint start without a database secret. The development-only database probe reports unavailable until a valid local secret is configured.

### Run locally

Terminal 1:

```powershell
./scripts/run-backend.ps1
```

Terminal 2:

```powershell
./scripts/run-web.ps1
```

The default addresses are:

- Web: `http://localhost:5173`
- API: `http://localhost:5090`
- Health: `http://localhost:5090/api/v1/health`
- Development OpenAPI: `http://localhost:5090/openapi/v1.json`

Override the browser API origin by copying `web/.env.example` to the ignored `web/.env.local` and changing `VITE_API_BASE_URL`.

Run Flutter on the Android Emulator:

```powershell
cd mobile
flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5090
```

For a physical Android device, use `http://YOUR_COMPUTER_LAN_IP:5090`, configure a temporary API LAN listener/firewall rule, and keep the phone and workstation on an authorized network. Never expose PostgreSQL. Debug Android builds alone allow local cleartext HTTP; shared or production environments require HTTPS.

### Build and test

Run all available checks:

```powershell
./scripts/verify.ps1
```

Or run components independently:

```powershell
dotnet restore backend/BuildPro.slnx
dotnet build backend/BuildPro.slnx --configuration Release
dotnet test backend/BuildPro.slnx --configuration Release

cd web
npm ci
npm run check

cd ../mobile
flutter pub get
flutter analyze
flutter test
```

### Security and deferred decisions

- Keep database passwords, tokens, signing material, private keys, and real data outside Git.
- `VITE_*` values are public browser configuration and must never contain secrets.
- No domain migration or automatic table creation exists yet; the approved 30-entity ERD remains the schema authority.
- Login, refresh/logout/revocation, exact state machines, money precision/rounding, concurrency/idempotency, submitted-quotation amendments, PO cancellation, receiving corrections, and exceptional administrator access remain deferred.
- No commit, push, merge, deployment, or database mutation is performed by the foundation scripts.

See [`docs/implementation/STEP_5_FOUNDATION.md`](docs/implementation/STEP_5_FOUNDATION.md) for verification evidence and remaining decisions.

## Project Team

- Ahmad Salameh
- Alaa Taha

## Supervisor

- Dr. Anas Toma

## Project Type

Graduation Project – Computer Engineering  
An-Najah National University  
Fall 2026

## Problem Statement

Construction material procurement is a multi-stage process that includes identifying material requirements, obtaining approvals, requesting quotations from suppliers, evaluating and comparing offers, issuing purchase orders, tracking deliveries, and verifying received materials at the project site. In many small and medium-sized construction projects, these activities are often managed through disconnected communication channels and documents, such as phone calls, messaging applications, spreadsheets, and paper or PDF quotations. This fragmented approach can make it difficult to track procurement activities consistently, monitor the status of material requests, compare supplier quotations efficiently, verify delivery quantities, and maintain reliable historical records of prices and supplier performance. As a result, project managers, site engineers, and procurement officers may lack clear and centralized visibility over the complete material procurement lifecycle.

## Project Objectives

BuildPro is proposed as a centralized B2B construction procurement and material supply management system that manages the workflow from material request and supplier quotation to purchase order, delivery, and site receiving. The system aims to provide project stakeholders with better traceability, supplier comparison, procurement visibility, and historical purchasing data through web and mobile applications.

## Target Users

BuildPro is primarily designed for construction companies and project teams involved in purchasing and supplying construction materials. The platform targets organizations and professionals who participate in the material procurement lifecycle, including construction companies, project managers, site engineers, procurement departments, and construction material suppliers. BuildPro aims to provide these users with a centralized environment for managing material requests, supplier quotations, purchase orders, deliveries, and site receiving activities.

## User Roles

BuildPro defines several user roles to represent the responsibilities of users within the construction procurement workflow. Each role is assigned specific permissions according to its responsibilities in the system. The main roles are Project/Company Manager, Site Engineer, Procurement Officer, Supplier, and System Administrator.

Project / Company Manager:
    Supervises projects, reviews and approves material requests, monitors procurement activities, and reviews reports and performance.
Site Engineer:
    Identifies material needs, creates material requests, monitors request status, and verifies materials received at the construction site.
Procurement Officer:
    Manages approved material requests, creates RFQs, communicates with suppliers, reviews and compares quotations, selects suppliers, and creates purchase orders.
Supplier:
    Receives RFQs, submits quotations, receives purchase orders, and updates material preparation and delivery status.
System Administrator:
    Manages the BuildPro platform, user accounts, companies, system settings, and overall platform administration.

## Core Workflow

BuildPro follows a structured procurement workflow that connects the Site Engineer, Project/Company Manager, Procurement Officer, and Supplier. The process begins when the Site Engineer identifies a material requirement and creates a Material Request. The request is then reviewed by the Project/Company Manager. Once approved, the Procurement Officer creates an RFQ and sends it to selected suppliers. Suppliers submit their quotations, which are reviewed and compared by the Procurement Officer. After selecting the appropriate supplier, a Purchase Order is created. The supplier prepares and delivers the materials to the project site, where the Site Engineer verifies the received quantities and records any shortages, damages, or other discrepancies. The completed transaction is stored in the system for reporting, price history, and supplier performance evaluation.

## Core Features

BuildPro provides a set of core features that support the complete construction material procurement lifecycle. These features cover user access and project management, material requests and approvals, supplier quotation management, purchase orders, delivery tracking, site receiving, and procurement monitoring. Together, they provide a centralized workflow connecting project managers, site engineers, procurement officers, and suppliers.

Authentication & Role-Based Access Control:
	Allows users to securely register/login and access system functions according to their assigned roles and permissions.
Company Management:
	Stores construction company information and manages users associated with the company.
Project Management:
	Allows authorized users to create and manage construction projects and associate procurement activities with specific projects.
Material Management:
	Maintains a centralized catalog of construction materials, categories, units, and specifications.
Supplier Management:
	Maintains supplier profiles, contact information, material categories, and procurement history.
Material Request Management:
	Allows the Site Engineer to create material requests specifying required materials, quantities, priority, required date, and notes.
Material Request Approval:
	Allows the Project/Company Manager to review, approve, reject, or request changes to submitted material requests.
RFQ Management:
	Allows the Procurement Officer to create a Request for Quotation from an approved Material Request and send it to selected suppliers.
Supplier Quotation Management:
	Allows suppliers to respond to RFQs by providing prices, available quantities, delivery times, payment terms, and other quotation details.
Quotation Comparison:
	Allows the Procurement Officer to compare supplier quotations based on price, availability, delivery time, and other purchasing criteria.
Supplier Selection:
	Allows the Procurement Officer to select the appropriate supplier after reviewing submitted quotations and record the selection decision.
Purchase Order Management:
	Generates and manages Purchase Orders based on approved supplier quotations.
Delivery Tracking:
	Allows suppliers and authorized users to track the status of an order from preparation until delivery to the construction site.
Site Receiving & Verification:
	Allows the Site Engineer to record the actual quantities received and confirm whether delivered materials match the Purchase Order.
Delivery Discrepancy Management:
	Records shortages, damaged materials, incorrect materials, rejected materials, and other delivery problems.
Partial Delivery Management:
	Supports situations where materials are delivered in multiple shipments and tracks remaining quantities.
Notifications:
	Notifies users about important events such as new material requests, approvals, RFQs, quotations, purchase orders, and deliveries.
Dashboard & Procurement Monitoring:
	Provides an overview of procurement activities, pending requests, active RFQs, purchase orders, deliveries, and important status information.

## Functional Requirements

BuildPro provides the main functions required to manage the construction material procurement lifecycle from material request to site receiving.

### 1. User Authentication and Access Control
- Users can securely log in and log out.
- Each user is assigned a specific role.
- System features are restricted according to user roles and permissions.

### 2. Company Management
- Authorized users can manage company information.
- Users can be added to the company and assigned appropriate roles.
- Projects and procurement activities are associated with the relevant company.

### 3. Project Management
- Authorized users can create, update, and manage construction projects.
- Material requests, RFQs, purchase orders, and deliveries are linked to specific projects.
- Project status can be monitored throughout its lifecycle.

### 4. Material Management
- Users can manage a centralized catalog of construction materials.
- Materials can include categories, units, descriptions, and specifications.
- Materials can be searched and filtered.

### 5. Supplier Management
- The system maintains supplier profiles and contact information.
- Suppliers can be associated with the material categories they provide.
- Procurement history related to each supplier can be stored and reviewed.

### 6. Material Request Management
- Site Engineers can create material requests for construction projects.
- Requests can contain multiple materials, quantities, required dates, priorities, and notes.
- Each material request has a unique identifier and status.

### 7. Material Request Approval
- Project or Company Managers can review submitted material requests.
- Requests can be approved, rejected, or returned for modification.
- Approval decisions, comments, users, and timestamps are recorded.

### 8. RFQ Management
- Procurement Officers can create Requests for Quotation (RFQs) from approved material requests.
- RFQs can be sent to multiple selected suppliers.
- RFQs include materials, quantities, required delivery dates, and submission deadlines.

### 9. Supplier Quotation Management
- Suppliers can view RFQs assigned to them.
- Suppliers can submit quotations containing prices, available quantities, delivery times, payment terms, and notes.
- The system records quotation submission details and status.

### 10. Quotation Comparison
- Procurement Officers can compare quotations submitted for the same RFQ.
- Quotations can be compared based on price, availability, delivery time, and payment terms.
- The system presents supplier offers in a clear comparison view.

### 11. Supplier Selection
- Procurement Officers can select a supplier based on received quotations.
- The selected supplier and quotation are recorded.
- A reason or note for the selection can be stored.

### 12. Purchase Order Management
- Purchase Orders can be created from selected supplier quotations.
- Purchase Orders contain supplier, project, material, quantity, price, and delivery information.
- Each Purchase Order has a unique identifier and status.

### 13. Delivery Tracking
- Suppliers can update the delivery status of Purchase Orders.
- Authorized users can monitor the current delivery status.
- Delivery status history is maintained by the system.

### 14. Site Receiving and Verification
- Site Engineers can record materials received at the construction site.
- The system compares ordered quantities with received quantities.
- Site Engineers can confirm successful delivery and receiving.

### 15. Delivery Discrepancy Management
- Site Engineers can report problems during receiving.
- Supported issues may include shortages, damaged materials, incorrect materials, rejected materials, and quality problems.
- Notes, images, and supporting documents can be attached to reported issues.

### 16. Partial Delivery Management
- A Purchase Order can be delivered through multiple shipments.
- The system tracks total received and remaining quantities.
- Purchase Orders remain partially delivered until the required quantities are completed or the order is closed.

### 17. Notifications
- Users receive notifications for important procurement events.
- Notifications may include material request approvals, new RFQs, submitted quotations, Purchase Orders, and delivery updates.

### 18. Dashboard and Procurement Monitoring
- Authorized users can access dashboards according to their roles.
- Dashboards provide information about pending requests, active RFQs, Purchase Orders, and deliveries.
- Users can monitor the overall status of procurement activities.

## Non-Functional Requirements

## Non-Functional Requirements

BuildPro should satisfy a set of non-functional requirements to ensure that the system is secure, reliable, usable, maintainable, and suitable for both web and mobile environments.

### 1. Security
- User passwords must be stored securely using password hashing.
- The system must implement authentication and role-based authorization.
- Users must only access functions and data permitted by their assigned roles.
- Sensitive data must not be exposed through the client applications or API responses.
- The system should validate user input to reduce security risks and invalid data.

### 2. Performance
- The system should provide acceptable response times for common operations such as login, material requests, RFQs, quotation viewing, and dashboard loading.
- Database queries should be optimized to handle increasing numbers of projects, suppliers, requests, and purchase orders.
- The system should avoid unnecessary API calls and excessive data loading.

### 3. Reliability
- The system should preserve data consistency throughout the procurement workflow.
- Critical operations such as approvals, quotation submissions, purchase orders, and receiving records should not be lost due to unexpected failures.
- The system should handle errors gracefully and provide meaningful error messages to users.

### 4. Usability
- The user interface should be clear, consistent, and easy to use.
- Common procurement operations should require a minimal number of steps.
- The system should provide clear feedback after important actions such as submitting, approving, rejecting, or updating a request.
- Navigation should be consistent across the web and mobile applications.

### 5. Maintainability
- The system should follow a modular and well-organized software architecture.
- The codebase should follow consistent naming conventions and coding standards.
- Major system components should be separated to simplify testing, debugging, and future development.
- The project should contain appropriate technical documentation.

### 6. Scalability
- The system architecture should support an increasing number of users, projects, suppliers, material requests, quotations, and purchase orders.
- The backend should be designed so that additional features and modules can be added without major restructuring.

### 7. Compatibility
- The web application should support modern desktop and mobile web browsers.
- The mobile application should provide a consistent experience on supported mobile devices.
- Both web and mobile applications should communicate with the same backend services through the system API.

### 8. Availability
- The system should remain available during normal operational use with minimal interruption.
- Unexpected application errors should not cause the entire system to become unavailable.
- The system should support deployment in a local environment at minimum, with the possibility of cloud deployment.

### 9. Data Integrity
- The system should prevent invalid or inconsistent procurement data.
- Relationships between projects, material requests, RFQs, quotations, purchase orders, deliveries, and suppliers must remain consistent.
- Quantities, prices, and order totals should be validated before important transactions are completed.

### 10. Auditability and Traceability
- Important procurement actions should record the responsible user and timestamp.
- The system should maintain sufficient history for actions such as request approval, quotation submission, supplier selection, purchase order creation, and delivery receiving.
- Authorized users should be able to trace a procurement transaction from the original Material Request to the final delivery.

### 11. Backup and Recovery
- Important system data should be backed up periodically.
- The system should provide a mechanism for recovering data in case of database or system failure.
- Backup procedures should minimize the risk of permanent loss of procurement records.

### 12. Responsiveness
- The web interface should adapt to different screen sizes.
- Important system functions should remain usable on desktop, tablet, and mobile-sized screens.

## MVP Scope

## MVP Scope

The Minimum Viable Product (MVP) of BuildPro will focus on implementing the complete core procurement workflow, starting from identifying a material need at the construction site and ending with receiving and verifying the delivered materials.

The MVP is designed to provide the essential functionality required to demonstrate the value of BuildPro while keeping the project achievable within the graduation project timeline.

### MVP User Roles

The MVP will support the following user roles:

- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier
- System Administrator

### MVP Features

#### 1. Authentication and Role-Based Access
- User login and logout.
- Role-based permissions.
- Access to system features according to the assigned user role.

#### 2. Company and User Management
- Manage basic company information.
- Add and manage company users.
- Assign roles to users.

#### 3. Project Management
- Create and manage construction projects.
- Assign users to projects.
- View project status and related procurement activities.

#### 4. Material Management
- Maintain a centralized material catalog.
- Define material categories, units, and specifications.
- Search and filter materials.

#### 5. Supplier Management
- Create and manage supplier profiles.
- Store supplier contact information.
- Associate suppliers with the material categories they provide.

#### 6. Material Request Management
- Site Engineers can create material requests for specific projects.
- Requests can contain multiple materials and quantities.
- Required date, priority, and notes can be specified.
- Material Request status can be tracked.

#### 7. Material Request Approval
- Project / Company Managers can review submitted requests.
- Requests can be approved, rejected, or returned for modification.
- Approval decisions and comments are recorded.

#### 8. RFQ Management
- Procurement Officers can create RFQs from approved Material Requests.
- RFQs can be sent to multiple suppliers.
- RFQ submission deadlines can be defined.

#### 9. Supplier Quotation Management
- Suppliers can view RFQs assigned to them.
- Suppliers can submit quotations including:
  - Unit price
  - Available quantity
  - Delivery time
  - Payment terms
  - Notes

#### 10. Quotation Comparison
- Procurement Officers can compare quotations submitted for the same RFQ.
- Quotations can be compared based on:
  - Price
  - Available quantity
  - Delivery time
  - Payment terms

#### 11. Supplier Selection
- Procurement Officers can select a supplier from the received quotations.
- The selected supplier and quotation are recorded.
- A selection note or reason can be added.

#### 12. Purchase Order Management
- Create Purchase Orders based on selected quotations.
- Store project, supplier, material, quantity, price, and delivery information.
- Track Purchase Order status.

#### 13. Delivery Tracking
- Suppliers can update delivery status.
- Supported statuses may include:
  - Confirmed
  - Preparing
  - Dispatched
  - Partially Delivered
  - Delivered

#### 14. Site Receiving
- Site Engineers can record received materials.
- The system compares ordered quantities with received quantities.
- Complete and partial deliveries are supported.

#### 15. Delivery Discrepancy Management
- Site Engineers can report delivery problems such as:
  - Short quantity
  - Damaged material
  - Incorrect material
  - Rejected material
- Notes and supporting images can be attached.

#### 16. Partial Delivery Management
- A Purchase Order can contain multiple deliveries.
- The system tracks:
  - Ordered quantity
  - Received quantity
  - Remaining quantity

#### 17. Notifications
- Users receive notifications for important procurement events such as:
  - New Material Requests
  - Approval decisions
  - New RFQs
  - Submitted quotations
  - Purchase Orders
  - Delivery updates

#### 18. Basic Dashboard
- Provide role-based procurement information.
- The dashboard may include:
  - Pending Material Requests
  - Open RFQs
  - Pending Quotations
  - Active Purchase Orders
  - Upcoming Deliveries
  - Delivery Issues


## Out of Scope


To keep BuildPro focused on construction material procurement and achievable within the graduation project timeline, the following areas are intentionally excluded from the current project scope:

- Full accounting and financial management.
- Payroll and employee salary management.
- Human Resources (HR) management.
- Employee attendance and time tracking.
- Full warehouse and inventory management.
- Equipment and machinery maintenance management.
- Construction workforce management.
- Full construction project scheduling and planning.
- Critical Path Method (CPM) or Primavera-like scheduling.
- Customer Relationship Management (CRM).
- Full contract management.
- Subcontractor management.
- Manufacturing or production management.
- Online payment processing.
- Tax and invoicing compliance systems.
- Banking integrations.
- ERP integrations.
- External accounting system integrations.
- Live GPS vehicle or delivery tracking.
- Fleet management.
- Advanced logistics route optimization.
- Complete document management systems.
- Advanced AI-based procurement automation.
- AI chatbot functionality.
- Automated supplier selection without human approval.
- Advanced machine-learning-based delay prediction.
- Full marketplace functionality for public buying and selling.
- E-commerce functionality for individual consumers.

BuildPro will remain focused on the following core procurement lifecycle:

## Open Questions



The following questions are still under discussion and should be resolved before finalizing the system design and detailed requirements.

### Procurement Workflow
- Does every Material Request require approval from the Project / Company Manager?
- Can a rejected Material Request be edited and resubmitted?
- Can one approved Material Request generate more than one RFQ?
- Can one RFQ contain materials from different Material Requests?
- Should an RFQ always be sent to multiple suppliers, or can it be sent to a single supplier when necessary?
- Who has the final authority to select a supplier: the Procurement Officer or the Project / Company Manager?
- Does supplier selection require manager approval before creating a Purchase Order?

### Quotations
- Can suppliers submit quotations for only some of the materials in an RFQ?
- Can suppliers update a submitted quotation before the RFQ deadline?
- Should expired quotations remain visible in the procurement history?
- Should quotation comparison include only price and delivery time, or also payment terms, availability, and supplier performance?

### Purchase Orders
- Can one RFQ generate multiple Purchase Orders for different suppliers?
- Can materials from the same RFQ be split between multiple suppliers?
- Does a Purchase Order require approval before being sent to the supplier?
- Can a Purchase Order be modified after it has been confirmed by the supplier?
- How should Purchase Order cancellation be handled?

### Delivery and Receiving
- Can one Purchase Order be delivered through multiple partial deliveries?
- Should the supplier be allowed to propose a different delivery date?
- What happens when the received quantity is less than the ordered quantity?
- How should damaged, incorrect, or rejected materials be handled?
- Should the Site Engineer be able to attach photos or documents during receiving?
- When should a Purchase Order be considered completed?

### Users and Permissions
- Can a user have more than one role?
- Can the same Site Engineer work on multiple projects?
- Can one Procurement Officer manage procurement activities for multiple projects?
- Who is allowed to create, edit, or deactivate supplier accounts?
- Should suppliers register themselves, or should their accounts be created or approved by the construction company?

### Company and Project Structure
- Will BuildPro initially support one construction company or multiple companies?
- Can a company manage multiple construction projects at the same time?
- Should users only see projects assigned to them?
- Should suppliers be shared across all projects within the same company?

### Materials
- Who is responsible for creating and maintaining the Material Catalog?
- Can Site Engineers request a material that does not already exist in the catalog?
- How detailed should material specifications be?
- Should BOQ Management be included in the MVP or postponed to a future version?

### Notifications
- Which events should generate notifications?
- Should notifications be available only inside the system or also as mobile push notifications?
- Should email notifications be included in the initial version?

### Documents and Attachments
- Which procurement records should support file attachments?
- Should quotations, Purchase Orders, delivery notes, and receiving documents be generated as PDFs?
- Should suppliers be able to upload their own quotation documents?

### Analytics and Reporting
- Should Supplier Performance be included in the MVP or added later?
- Which supplier performance indicators should be measured?
- Should Price History be included in the first version?
- Which reports are essential for the graduation project?

### Web and Mobile Applications
- Which functions must be available on both the Web and Mobile applications?
- Are there functions that should exist only on the Web application?
- Should suppliers use both Web and Mobile applications?
- Which workflows should be optimized specifically for Site Engineers using mobile devices?

### Technical Decisions
- Which technology stack will be used for the Web, Mobile, Backend, and Database?
- Which authentication mechanism will be used?
- Will the system be deployed to the cloud or demonstrated primarily in a local environment?
- How will file storage and notifications be implemented?
