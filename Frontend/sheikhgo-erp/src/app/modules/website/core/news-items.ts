export interface InsightArticle {
  id: string;
  category: 'Software delivery' | 'Integration planning' | 'Responsible AI';
  title: string;
  excerpt: string;
  sections: readonly {
    heading: string;
    body: string;
  }[];
}

export const INSIGHT_ARTICLES: readonly InsightArticle[] = [
  {
    id: 'scope-software-project',
    category: 'Software delivery',
    title: 'How to scope a software project before development begins',
    excerpt: 'A practical way to turn an initial idea into an agreed, testable first release.',
    sections: [
      {
        heading: 'Start with the workflow',
        body: 'Describe who needs the software, what they do today, where the process slows down and which decisions the system must support. Include exceptions and hand-offs, not only the ideal path.',
      },
      {
        heading: 'Define a useful first release',
        body: 'Separate essential outcomes from later enhancements. For each capability, agree the user, expected behavior, data required and acceptance criteria. This makes trade-offs visible before they become delivery surprises.',
      },
      {
        heading: 'Make dependencies explicit',
        body: 'List source systems, data owners, access requirements, compliance constraints and external interfaces. Validate uncertain dependencies early and record what must be true before a delivery estimate is treated as firm.',
      },
      {
        heading: 'Plan for ownership after launch',
        body: 'Agree who will operate the application, manage access, review issues and approve changes. A maintainable first release includes a handover and support plan, not just a deployment date.',
      },
    ],
  },
  {
    id: 'integration-planning',
    category: 'Integration planning',
    title: 'A practical checklist for planning an API integration',
    excerpt: 'The questions that help teams reduce duplicate work and make system connections supportable.',
    sections: [
      {
        heading: 'Confirm the source of truth',
        body: 'For every exchanged field, identify which system owns it and which team can correct it. Define how conflicts, deletions and delayed updates should be handled.',
      },
      {
        heading: 'Review the interface before estimating',
        body: 'Check the vendor documentation, authentication method, permissions, rate limits, test environment and terms of use. Confirm that the required operations and data are actually available.',
      },
      {
        heading: 'Design for failure and replay',
        body: 'Specify timeouts, retries, duplicate protection, reconciliation and alerting. Decide how an operator can see and resolve a record that could not be synchronized.',
      },
      {
        heading: 'Test representative cases',
        body: 'Validate normal records, missing values, updates, rejected requests and recovery after an outage. Document who monitors the integration and who owns changes on each side.',
      },
    ],
  },
  {
    id: 'responsible-business-ai',
    category: 'Responsible AI',
    title: 'Where AI automation fits into a business workflow',
    excerpt: 'Use AI where it can assist a bounded task, while keeping access, review and accountability clear.',
    sections: [
      {
        heading: 'Choose a specific task',
        body: 'Begin with a repeatable, limited task such as sorting a request or preparing a summary. Compare an AI approach with simpler rules or search before selecting a model.',
      },
      {
        heading: 'Check data and permissions',
        body: 'Identify the information the system may use, who is allowed to see it and whether the chosen service can process it under the organization’s requirements. Do not send sensitive records to an unapproved provider.',
      },
      {
        heading: 'Keep consequential actions reviewable',
        body: 'For decisions that affect people, money or operations, define when a person must approve the result. Make the evidence, uncertainty and override path clear to the user.',
      },
      {
        heading: 'Evaluate and monitor',
        body: 'Create representative examples, review failure modes and measure quality against the task before release. Define an owner who can monitor changes in data, model behavior and user feedback.',
      },
    ],
  },
];

/** Kept as an alias for the existing home-page import while insights move to their own route. */
export const NEWS_ANNOUNCEMENTS = INSIGHT_ARTICLES;
