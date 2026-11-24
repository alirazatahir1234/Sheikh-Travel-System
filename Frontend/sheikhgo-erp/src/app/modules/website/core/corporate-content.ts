export interface ServiceFaq {
  question: string;
  answer: string;
}

export interface CorporateService {
  slug: string;
  title: string;
  icon: string;
  summary: string;
  introduction: string;
  problems: readonly string[];
  solutions: readonly string[];
  capabilities: readonly string[];
  technologyFocus: string;
  useCases: readonly string[];
  faqs: readonly ServiceFaq[];
}

export interface CorporateCard {
  title: string;
  description: string;
  icon: string;
  link: string;
  label: string;
  image?: string;
  imageAlt?: string;
}

export interface CorporateDirectoryPage {
  kicker: string;
  title: string;
  description: string;
  note?: string;
  cards: readonly CorporateCard[];
}

export const CORPORATE_SERVICES: readonly CorporateService[] = [
  {
    slug: 'custom-software-development',
    title: 'Custom Software Development',
    icon: 'architecture',
    summary: 'Purpose-built software for the way your business actually operates.',
    introduction:
      'We work with your team to turn business rules, user needs and operational constraints into maintainable software. Delivery can start with a focused workflow or span a complete business platform.',
    problems: [
      'Important work is split between spreadsheets, email and disconnected tools.',
      'Off-the-shelf products do not reflect your approval rules or operating model.',
      'Teams need a clear technical plan before committing to a large build.',
    ],
    solutions: [
      'Shape the product scope with stakeholders and define measurable acceptance criteria.',
      'Design a secure application architecture that can evolve with the business.',
      'Deliver in reviewable increments with documented ownership and handover.',
    ],
    capabilities: [
      'Business workflow and domain modeling',
      'Web platforms, portals and internal tools',
      'Role-based access, audit trails and reporting',
      'Integration planning and production support',
    ],
    technologyFocus: 'C#/.NET, Angular, Flutter, TypeScript and web APIs are part of our current delivery stack. The final stack is selected against your team, hosting and maintenance requirements.',
    useCases: ['Replacing spreadsheet-led processes', 'Building a new digital product', 'Extending an existing business platform'],
    faqs: [
      { question: 'How do you estimate a custom software project?', answer: 'We first clarify users, workflows, integrations, constraints and acceptance criteria. We then propose a phased scope and estimate; unknowns are called out rather than hidden in a fixed price.' },
      { question: 'Can you work with an existing application?', answer: 'Yes. We can assess its architecture and delivery risks, then agree whether to extend, integrate, modernize or replace specific parts.' },
    ],
  },
  {
    slug: 'web-development',
    title: 'Web Development',
    icon: 'web',
    summary: 'Responsive web products and business applications built for real workflows.',
    introduction:
      'We design and build browser-based applications for customers, employees and operations teams. Each engagement connects the interface, application logic and integration boundaries to the goals of the product.',
    problems: [
      'A public website or portal does not support the complete customer journey.',
      'Internal teams rely on manual work because systems do not share information.',
      'A current web application is difficult to use, test or extend.',
    ],
    solutions: [
      'Create clear journeys for the people who use the product every day.',
      'Connect interfaces to documented services and business rules.',
      'Build accessible, responsive pages with maintainable component boundaries.',
    ],
    capabilities: ['Customer and partner portals', 'Business dashboards and ERP interfaces', 'Responsive product websites', 'API-connected workflows and reporting'],
    technologyFocus: 'Angular and TypeScript are used in our current web applications, with .NET APIs where the solution requires them. Hosting and third-party services are chosen during discovery.',
    useCases: ['B2B portals', 'Operations dashboards', 'Booking and service workflows'],
    faqs: [
      { question: 'Do you build both websites and web applications?', answer: 'Yes. We scope marketing websites, customer portals and data-driven applications according to their different content, performance, accessibility and integration needs.' },
      { question: 'Can the application connect to our existing APIs?', answer: 'We can assess the API documentation, access model and data requirements, then plan an integration that respects the source system and its limits.' },
    ],
  },
  {
    slug: 'mobile-app-development',
    title: 'Mobile App Development',
    icon: 'phone_iphone',
    summary: 'Mobile experiences that support customers and teams beyond the desktop.',
    introduction:
      'We build mobile applications around the tasks people need to complete in the field and on the move. The work includes interaction design, API connectivity, release planning and a supportable handover.',
    problems: [
      'Field teams cannot reliably complete work from a desktop-first system.',
      'A mobile app duplicates data entry instead of supporting a connected workflow.',
      'A product needs consistent iOS and Android experiences with shared behavior.',
    ],
    solutions: [
      'Map the mobile journey, connectivity conditions and device constraints.',
      'Integrate with the approved backend and handle loading, validation and errors clearly.',
      'Plan testing, release readiness and ongoing version maintenance.',
    ],
    capabilities: ['iOS and Android application delivery', 'Field operations and driver workflows', 'API-backed forms, records and notifications', 'Mobile usability and release support'],
    technologyFocus: 'Flutter is part of our current mobile delivery stack. API, authentication and device capabilities are confirmed during discovery instead of assumed.',
    useCases: ['Driver and field-staff applications', 'Customer self-service apps', 'Mobile extensions to enterprise systems'],
    faqs: [
      { question: 'Can one mobile application support both major platforms?', answer: 'We use cross-platform approaches where they fit the product and device requirements. Platform-specific capabilities are validated before the architecture is agreed.' },
      { question: 'Can the app work when connectivity is limited?', answer: 'Offline behavior depends on the workflow and data-synchronization requirements. We define what can be stored, reconciled and retried before implementation.' },
    ],
  },
  {
    slug: 'erp-enterprise-solutions',
    title: 'ERP & Enterprise Solutions',
    icon: 'account_tree',
    summary: 'Connected systems for finance, operations, people and decision-makers.',
    introduction:
      'We help organizations structure enterprise workflows around reliable records, clear permissions and useful reporting. The solution may extend an existing ERP, connect systems or deliver a focused operational platform.',
    problems: [
      'Departments maintain separate records and reconcile them manually.',
      'Approvals, ownership and operational status are difficult to trace.',
      'Reporting depends on inconsistent or delayed information.',
    ],
    solutions: [
      'Map the processes, system-of-record boundaries and access requirements.',
      'Model shared workflows with clear permissions and traceable changes.',
      'Integrate reporting and operational views without inventing a new source of truth.',
    ],
    capabilities: ['Enterprise workflow and ERP extensions', 'Role-based administration', 'Operational dashboards and reporting', 'Data migration and system integration planning'],
    technologyFocus: 'Our existing platform work uses .NET services, Angular interfaces and relational data models. Enterprise hosting, security controls and external systems are confirmed with your IT team.',
    useCases: ['Multi-department workflow management', 'Fleet and travel operations', 'Enterprise portals and management reporting'],
    faqs: [
      { question: 'Do you replace our current ERP?', answer: 'Not by default. We assess the current system and may recommend integration, a targeted extension or a phased replacement where the business case supports it.' },
      { question: 'How do you approach legacy data?', answer: 'We identify data owners, quality issues, mappings and retention needs first. Migration is planned and validated with representative records before production use.' },
    ],
  },
  {
    slug: 'ai-machine-learning',
    title: 'AI & Machine Learning',
    icon: 'psychology',
    summary: 'Practical AI features grounded in suitable data, measurable tasks and human review.',
    introduction:
      'We assess whether AI or machine learning is appropriate for a business problem before proposing a model. The work focuses on data readiness, evaluation, privacy boundaries and a safe path from prototype to production.',
    problems: [
      'Teams are asked to add AI without a clearly defined business task.',
      'Source data may be incomplete, inconsistent or unsuitable for the intended result.',
      'Generated outputs need evaluation, access controls and human oversight.',
    ],
    solutions: [
      'Select a bounded use case and establish a baseline for evaluating it.',
      'Review data access, quality, privacy and model/provider options.',
      'Prototype with review controls and define monitoring before wider use.',
    ],
    capabilities: ['AI feasibility and data-readiness reviews', 'Model-assisted classification and extraction', 'Grounded assistants over approved information', 'Evaluation, guardrails and human review design'],
    technologyFocus: 'Model providers and machine-learning frameworks are selected only after data, privacy, hosting and evaluation requirements are understood. We do not promise a model outcome before validating the use case.',
    useCases: ['Document and request triage', 'Knowledge assistants', 'Operational forecasting or anomaly review when data supports it'],
    faqs: [
      { question: 'Do all business problems need machine learning?', answer: 'No. A deterministic workflow, search improvement or rules-based automation can be more reliable and easier to govern. Discovery compares those options.' },
      { question: 'How do you reduce incorrect AI output?', answer: 'We define evidence sources, evaluation cases, confidence handling and human approval. The controls depend on the risk and impact of the task.' },
    ],
  },
  {
    slug: 'ai-automation',
    title: 'AI Automation',
    icon: 'smart_toy',
    summary: 'Assistants and workflow automation with defined tools, permissions and approvals.',
    introduction:
      'We connect automation to specific, reviewable business tasks. A copilot can help users find information or prepare an action; sensitive or consequential actions remain subject to the permissions and approval process agreed with your team.',
    problems: [
      'Repeated hand-offs create delays and inconsistent follow-through.',
      'A chatbot cannot complete useful work because it is disconnected from approved tools.',
      'Automation needs to be auditable and easy for people to override.',
    ],
    solutions: [
      'Choose a bounded workflow and document what automation may and may not do.',
      'Connect approved tools with explicit authorization and validation.',
      'Add human confirmation, event logging and a fallback path for exceptions.',
    ],
    capabilities: ['Workflow and notification automation', 'Tool-connected copilots', 'Human approval and exception handling', 'Operational summaries and task assistance'],
    technologyFocus: 'Automation can use existing .NET services and APIs, with model or workflow providers chosen after security and data-flow review. Integrations are confirmed individually.',
    useCases: ['Internal service-desk triage', 'Operational summaries', 'Human-approved updates to business workflows'],
    faqs: [
      { question: 'Can an AI copilot make changes in our systems?', answer: 'Only when the action is explicitly scoped, authorized and tested. We can keep actions read-only or require a human approval step.' },
      { question: 'Can automation work across our existing tools?', answer: 'Potentially, if the tools expose supported APIs or other approved interfaces. Access, rate limits and vendor terms are checked before a commitment.' },
    ],
  },
  {
    slug: 'api-third-party-integrations',
    title: 'API & Third-Party Integrations',
    icon: 'hub',
    summary: 'Reliable connections between your product and the systems it depends on.',
    introduction:
      'We design integrations around documented interfaces, data ownership and failure handling. The goal is to exchange the right information safely without creating hidden dependencies or duplicate sources of truth.',
    problems: [
      'Staff re-enter the same information across multiple systems.',
      'An integration fails silently or leaves records in an uncertain state.',
      'Vendor API limits, authentication and data mappings are not understood early.',
    ],
    solutions: [
      'Confirm vendor documentation, credentials, permissions and environment access.',
      'Define data mappings, retries, idempotency and operational visibility.',
      'Test edge cases and agree who owns support on each side of the connection.',
    ],
    capabilities: ['REST API design and integration', 'Webhook and event workflow planning', 'Data mapping and synchronization', 'Error handling, retries and integration monitoring'],
    technologyFocus: 'Our current applications use .NET APIs and TypeScript clients. Vendor protocols, authentication methods and production access are validated for each integration.',
    useCases: ['Payment and finance systems', 'CRM and ERP synchronization', 'Maps, messaging and operations services'],
    faqs: [
      { question: 'Can you integrate any third-party platform?', answer: 'No universal compatibility is assumed. The platform must provide an accessible, permitted interface and the required data. We confirm feasibility with its documentation and owner.' },
      { question: 'How do you handle failed synchronization?', answer: 'The design specifies retries, duplicate protection, reconciliation and alerting according to the consequences of delayed or repeated updates.' },
    ],
  },
  {
    slug: 'cloud-devops',
    title: 'Cloud & DevOps',
    icon: 'cloud',
    summary: 'Repeatable delivery, environments and operational practices for dependable software.',
    introduction:
      'We help teams make software releases more predictable and systems easier to operate. Cloud and DevOps work starts with your existing hosting, security policies, team skills and recovery requirements.',
    problems: [
      'Releases depend on manual steps that are difficult to repeat.',
      'Development and production environments behave differently.',
      'Backups, monitoring and recovery responsibilities are unclear.',
    ],
    solutions: [
      'Document the deployment path, ownership and environment boundaries.',
      'Automate suitable build, test and release steps.',
      'Agree observability, backup and recovery practices with the operating team.',
    ],
    capabilities: ['CI/CD pipeline design and maintenance', 'Containerized application delivery', 'Environment and configuration planning', 'Monitoring, backup and release-readiness reviews'],
    technologyFocus: 'Our current delivery uses CI pipelines and container tooling. Cloud provider, managed services and deployment topology are chosen to fit your controls and operating model.',
    useCases: ['Modernizing a manual release process', 'Preparing a web platform for production', 'Improving recovery and deployment documentation'],
    faqs: [
      { question: 'Which cloud providers do you support?', answer: 'We assess your existing account, organization policies and operational skills before recommending a provider or deployment model. We do not assume one provider fits every client.' },
      { question: 'Can you work with our current DevOps team?', answer: 'Yes. We can collaborate on architecture, pipelines and runbooks, with access and responsibilities agreed before changes are made.' },
    ],
  },
  {
    slug: 'ui-ux-design',
    title: 'UI/UX Design',
    icon: 'design_services',
    summary: 'Clear, accessible product experiences shaped around user tasks.',
    introduction:
      'We make complex workflows easier to understand and complete. Design work connects research, information architecture, interaction patterns and implementation constraints so that polished interfaces remain practical to build.',
    problems: [
      'Users struggle to find the next step in a complex application.',
      'Interfaces have inconsistent patterns across screens and teams.',
      'A redesign risks changing appearance without improving task completion.',
    ],
    solutions: [
      'Map user roles, tasks and the information each decision requires.',
      'Prototype important journeys and review them with stakeholders.',
      'Use accessible, reusable interface patterns that can be implemented and maintained.',
    ],
    capabilities: ['User journey and workflow mapping', 'Information architecture and interaction design', 'Responsive interface design', 'Accessibility and design-system guidance'],
    technologyFocus: 'Design decisions are validated against the delivery stack and target devices. Our current product interfaces are built with Angular for web and Flutter for mobile.',
    useCases: ['Enterprise dashboards', 'Customer portals', 'Mobile field workflows'],
    faqs: [
      { question: 'Can you improve an existing interface without rebuilding it?', answer: 'Yes. We can review the current experience and prioritize changes that fit the existing architecture and release plan.' },
      { question: 'How is accessibility considered?', answer: 'We include semantic structure, keyboard interaction, clear focus states, readable contrast and assistive-technology checks in the design and implementation criteria.' },
    ],
  },
  {
    slug: 'it-consultancy',
    title: 'IT Consultancy',
    icon: 'support_agent',
    summary: 'Independent technical guidance for product, architecture and delivery decisions.',
    introduction:
      'We help business and technology leaders make informed decisions about software investment. Advice is grounded in your current systems, team capacity, data responsibilities and the outcome you need.',
    problems: [
      'A technology purchase or build is being considered without a clear evaluation framework.',
      'Technical risks are blocking a product roadmap or procurement decision.',
      'Teams need an actionable plan rather than a high-level slide deck.',
    ],
    solutions: [
      'Review current workflows, architecture and constraints with relevant stakeholders.',
      'Compare build, buy, integration and modernization options.',
      'Provide a prioritized roadmap with assumptions, risks and next steps.',
    ],
    capabilities: ['Architecture and platform reviews', 'Technology and integration assessments', 'Product roadmaps and delivery planning', 'Technical due diligence and risk reviews'],
    technologyFocus: 'We assess solutions across web, mobile, enterprise and API architecture, including .NET, Angular and Flutter where relevant to your existing estate.',
    useCases: ['Planning a new digital product', 'Reviewing a proposed ERP or integration', 'Reducing technical delivery risk'],
    faqs: [
      { question: 'Can consultancy be delivered before a build commitment?', answer: 'Yes. An assessment can be a standalone engagement with findings and recommendations that your team can use independently.' },
      { question: 'Will you recommend only technologies your team uses?', answer: 'Recommendations consider your requirements, existing systems and operating capability. Any skill or vendor assumptions are documented for review.' },
    ],
  },
  {
    slug: 'maintenance-support',
    title: 'Maintenance & Support',
    icon: 'build_circle',
    summary: 'Ongoing care that keeps software understandable, secure and supportable.',
    introduction:
      'We help teams maintain business-critical applications after launch. Support scope is agreed around system ownership, access, service hours and response expectations rather than an assumed universal SLA.',
    problems: [
      'Small defects and dependency updates accumulate into larger risks.',
      'Knowledge is concentrated in a few people or undocumented release steps.',
      'Users need a clear route to report issues and track their resolution.',
    ],
    solutions: [
      'Establish an application baseline, support boundaries and escalation path.',
      'Prioritize fixes, dependency updates and technical debt transparently.',
      'Maintain release notes and operational documentation as the system changes.',
    ],
    capabilities: ['Defect triage and corrective maintenance', 'Dependency and framework updates', 'Performance and reliability reviews', 'Release support and technical documentation'],
    technologyFocus: 'Support can cover existing .NET, Angular and Flutter applications after an initial review. Access, environments and change-control requirements are agreed before work begins.',
    useCases: ['Taking over a maintained application', 'Supporting a product after launch', 'Planning incremental modernization'],
    faqs: [
      { question: 'Do you offer a guaranteed response time?', answer: 'Response times depend on the agreed support scope, coverage window and escalation model. They are documented in the engagement terms before service begins.' },
      { question: 'Can you support software built by another team?', answer: 'Yes, after a technical and access review. We document the baseline and any risks that affect supportability before agreeing the ongoing scope.' },
    ],
  },
];

export const CORPORATE_PRODUCTS: readonly CorporateCard[] = [
  {
    title: 'SheikhGo Nexus',
    description: 'Our independent GPS tracking and fleet management product division for transport and fleet operations.',
    icon: 'hub',
    link: '/nexus',
    label: 'Explore Nexus',
  },
  {
    title: 'Fleet Management System',
    description: 'Vehicle, driver, trip, fuel and maintenance workflows delivered through the Nexus operations platform.',
    icon: 'local_shipping',
    link: '/fleet-management',
    label: 'Fleet solution',
  },
  {
    title: 'Vehicle Rental Management',
    description: 'Rental availability, rates, bookings and operating workflows for rental businesses.',
    icon: 'key',
    link: '/vehicle-rental',
    label: 'Rental solution',
  },
  {
    title: 'Travel Management ERP',
    description: 'Connected travel and transportation operations for bookings, vehicles and customer workflows.',
    icon: 'flight_takeoff',
    link: '/transportation-operations',
    label: 'Travel solution',
  },
  {
    title: 'Business Management Solutions',
    description: 'Enterprise workflows and internal platforms shaped to the organization and its systems.',
    icon: 'domain',
    link: '/services/erp-enterprise-solutions',
    label: 'Discuss a solution',
  },
  {
    title: 'AI Business Solutions',
    description: 'AI and workflow automation scoped around approved data, tools and human oversight.',
    icon: 'auto_awesome',
    link: '/ai-solutions',
    label: 'Explore AI',
  },
];

export const CORPORATE_INDUSTRIES: readonly CorporateCard[] = [
  {
    title: 'Logistics & Fleet',
    description: 'Coordinate vehicles, drivers, trips and fleet operations with a clearer operational picture.',
    icon: 'local_shipping',
    link: '/logistics-fleet',
    label: 'Explore fleet solutions',
  },
  {
    title: 'Travel & Transportation',
    description: 'Connect travel services, bookings, customers and transportation workflows.',
    icon: 'flight_takeoff',
    link: '/transportation-operations',
    label: 'Explore travel solutions',
  },
  {
    title: 'Healthcare',
    description: 'Plan scheduling, service coordination and information workflows around the organization’s requirements.',
    icon: 'health_and_safety',
    link: '/contact',
    label: 'Discuss your requirements',
  },
  {
    title: 'Retail & E-commerce',
    description: 'Connect customer journeys, inventory workflows and the systems that support fulfillment.',
    icon: 'shopping_bag',
    link: '/contact',
    label: 'Discuss your requirements',
  },
  {
    title: 'Finance',
    description: 'Improve internal workflows and reporting while respecting access and audit requirements.',
    icon: 'account_balance',
    link: '/contact',
    label: 'Discuss your requirements',
  },
  {
    title: 'Education',
    description: 'Support administrative, communication and service workflows across education organizations.',
    icon: 'school',
    link: '/contact',
    label: 'Discuss your requirements',
  },
  {
    title: 'Real Estate',
    description: 'Connect property, customer and field-service workflows with the tools already in use.',
    icon: 'apartment',
    link: '/contact',
    label: 'Discuss your requirements',
  },
  {
    title: 'Manufacturing',
    description: 'Make operational information and hand-offs easier to manage across production workflows.',
    icon: 'precision_manufacturing',
    link: '/contact',
    label: 'Discuss your requirements',
  },
];

export const CORPORATE_PORTFOLIO: readonly CorporateCard[] = [
  {
    title: 'SheikhGo Nexus',
    description: 'A SheikhGo-owned fleet and travel operations platform combining GPS visibility with day-to-day workflows.',
    icon: 'hub',
    link: '/nexus',
    label: 'View product',
    image: '/website/nexus/fleet-intelligence-dashboard.jpg',
    imageAlt: 'SheikhGo Nexus product dashboard',
  },
  {
    title: 'SheikhGo Fleet',
    description: 'A companion mobile application for driver and staff workflows across the SheikhGo platform.',
    icon: 'phone_iphone',
    link: '/nexus',
    label: 'Explore mobile capabilities',
    image: '/website/demo/sheikhgo-nexus-mobile-promo-poster.jpg',
    imageAlt: 'SheikhGo Fleet mobile application promotion',
  },
];

export const TECHNOLOGY_STACK = [
  { title: '.NET', detail: 'Application services and APIs', icon: 'terminal' },
  { title: 'Angular', detail: 'Web applications and ERP experiences', icon: 'web' },
  { title: 'Flutter', detail: 'Cross-platform mobile applications', icon: 'phone_android' },
  { title: 'TypeScript', detail: 'Typed web application development', icon: 'code' },
  { title: 'CI/CD & containers', detail: 'Repeatable build and deployment workflows', icon: 'deployed_code' },
] as const;

export const DELIVERY_PROCESS = [
  { title: 'Discover', detail: 'Understand users, workflows, constraints, data and the business outcome.' },
  { title: 'Define', detail: 'Agree scope, architecture, risks, milestones and acceptance criteria.' },
  { title: 'Design', detail: 'Shape the experience, system boundaries and integration approach before implementation.' },
  { title: 'Build & validate', detail: 'Deliver in reviewable increments and test the agreed behaviors with your team.' },
  { title: 'Launch & support', detail: 'Plan release, handover, ownership and the support model for what comes next.' },
] as const;

export const WHY_SHEIKHGO = [
  { title: 'Business-first engineering', detail: 'Start with the workflow and outcome, then choose the technology that fits.', icon: 'business_center' },
  { title: 'Product and delivery perspective', detail: 'Our own software products inform practical decisions about operations and support.', icon: 'inventory_2' },
  { title: 'Clear scope and trade-offs', detail: 'Assumptions, integration dependencies and delivery risks are discussed early.', icon: 'fact_check' },
  { title: 'Built for maintainability', detail: 'Prioritize accessible interfaces, documented systems and a handover your team can use.', icon: 'verified' },
] as const;

export const NEXUS_CAPABILITIES = [
  { title: 'Live GPS Tracking', detail: 'View current vehicle positions from connected devices and available location data.', icon: 'my_location' },
  { title: 'Fleet Management', detail: 'Organize vehicle records and fleet operations in a shared workspace.', icon: 'local_shipping' },
  { title: 'Driver Management', detail: 'Maintain driver information and connect people with operational assignments.', icon: 'badge' },
  { title: 'Trip Management', detail: 'Coordinate trip records, assignments and operational status.', icon: 'route' },
  { title: 'Route History', detail: 'Review recorded trips and available location history.', icon: 'history' },
  { title: 'Geofencing', detail: 'Configure geographic boundaries and related entry or exit events.', icon: 'fence' },
  { title: 'Fuel Monitoring', detail: 'Record fuel workflows and display telemetry where the connected data source provides it.', icon: 'local_gas_station' },
  { title: 'Vehicle Telemetry', detail: 'Use supported telemetry fields according to device model and incoming data.', icon: 'sensors' },
  { title: 'GPS Device Management', detail: 'Associate tracking devices with vehicles and review available device status.', icon: 'gps_fixed' },
  { title: 'Alerts & Notifications', detail: 'Surface configured operational and GPS events for follow-up.', icon: 'notifications_active' },
  { title: 'Reports & Analytics', detail: 'Review operational records and reporting views for supported modules.', icon: 'analytics' },
  { title: 'Mobile Applications', detail: 'Extend selected fleet and driver workflows to mobile experiences.', icon: 'smartphone' },
  { title: 'API Integrations', detail: 'Discuss integration requirements and validate each external interface before commitment.', icon: 'api' },
] as const;

export const NEXUS_INTEGRATIONS = [
  {
    name: 'Traccar',
    status: 'Existing platform integration',
    detail: 'The current SheikhGo GPS information describes a Traccar-backed data path. Device models, protocols and available fields still require deployment-specific validation.',
    verified: true,
  },
  {
    name: 'Teltonika',
    status: 'Compatibility review required',
    detail: 'Support is not assumed for every model or firmware. We confirm the device protocol, configuration and required data before promising compatibility.',
    verified: false,
  },
  {
    name: 'Queclink',
    status: 'Compatibility review required',
    detail: 'Support is not assumed for every model or firmware. We confirm the device protocol, configuration and required data before promising compatibility.',
    verified: false,
  },
  {
    name: 'Jimi IoT',
    status: 'Compatibility review required',
    detail: 'Support is not assumed for every model or firmware. We confirm the device protocol, configuration and required data before promising compatibility.',
    verified: false,
  },
] as const;

export const CORPORATE_DIRECTORIES: Record<string, CorporateDirectoryPage> = {
  services: {
    kicker: 'Software engineering & technology consulting',
    title: 'Services',
    description: 'From product strategy and custom software to enterprise platforms, AI and ongoing support, our services address the complete software lifecycle.',
    cards: CORPORATE_SERVICES.map(service => ({
      title: service.title,
      description: service.summary,
      icon: service.icon,
      link: `/services/${service.slug}`,
      label: 'Explore service',
    })),
  },
  products: {
    kicker: 'Products & solutions',
    title: 'Technology for connected business operations',
    description: 'Explore SheikhGo Nexus and the operational solutions we deliver through our product platform and software engineering practice.',
    note: 'SheikhGo Nexus is our independent fleet and GPS product division. Other solution categories describe configurable Nexus workflows or custom delivery, not separate SaaS products unless agreed in scope.',
    cards: CORPORATE_PRODUCTS,
  },
  industries: {
    kicker: 'Industries',
    title: 'Software shaped around your operating context',
    description: 'We work with teams whose workflows, systems and users have different operational constraints. Start with the problem and we will assess the right approach together.',
    cards: CORPORATE_INDUSTRIES,
  },
  portfolio: {
    kicker: 'Portfolio',
    title: 'Products from the SheikhGo ecosystem',
    description: 'These are SheikhGo-owned products and product interfaces that demonstrate our engineering work. We do not publish client names, project outcomes or testimonials without permission.',
    note: 'The portfolio currently focuses on products in our own ecosystem; no external client case studies or performance statistics are presented.',
    cards: CORPORATE_PORTFOLIO,
  },
};
