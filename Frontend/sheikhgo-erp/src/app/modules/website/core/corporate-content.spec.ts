import {
  CORPORATE_SERVICES,
  NEXUS_CAPABILITIES,
  NEXUS_INTEGRATIONS,
} from './corporate-content';

describe('corporate website content', () => {
  it('provides complete detail-page content for each requested service', () => {
    const expectedSlugs = [
      'custom-software-development',
      'web-development',
      'mobile-app-development',
      'erp-enterprise-solutions',
      'ai-machine-learning',
      'ai-automation',
      'api-third-party-integrations',
      'cloud-devops',
      'ui-ux-design',
      'it-consultancy',
      'maintenance-support',
    ];

    expect(CORPORATE_SERVICES.map(service => service.slug)).toEqual(expectedSlugs);
    for (const service of CORPORATE_SERVICES) {
      expect(service.introduction.length).toBeGreaterThan(0);
      expect(service.problems.length).toBeGreaterThan(0);
      expect(service.solutions.length).toBeGreaterThan(0);
      expect(service.capabilities.length).toBeGreaterThan(0);
      expect(service.technologyFocus.length).toBeGreaterThan(0);
      expect(service.useCases.length).toBeGreaterThan(0);
      expect(service.faqs.length).toBeGreaterThan(0);
    }
  });

  it('documents Nexus capabilities and qualifies unverified device compatibility', () => {
    expect(NEXUS_CAPABILITIES.map(capability => capability.title)).toContain('Live GPS Tracking');
    expect(NEXUS_CAPABILITIES.map(capability => capability.title)).toContain('GPS Device Management');
    expect(NEXUS_INTEGRATIONS.map(integration => integration.name)).toEqual([
      'Traccar',
      'Teltonika',
      'Queclink',
      'Jimi IoT',
    ]);
    expect(NEXUS_INTEGRATIONS.filter(integration => integration.verified).map(integration => integration.name)).toEqual([
      'Traccar',
    ]);
  });
});
