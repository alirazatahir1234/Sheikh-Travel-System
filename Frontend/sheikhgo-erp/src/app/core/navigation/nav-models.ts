export interface NavItem {
  id: string;
  label: string;
  icon: string;
  route: string;
  adminOnly?: boolean;
  /** Platform tools (Menus, Migrations, Database Reset…): SUPER_ADMIN only, not company admins. */
  superAdminOnly?: boolean;
  moduleKey?: string;
  queryParams?: Record<string, string>;
}

export interface NavGroup {
  id: string;
  label: string;
  icon: string;
  items: NavItem[];
  collapsible: boolean;
}

export interface ResolvedMenu {
  groups: NavGroup[];
  standaloneItems: NavItem[];
  isDriverLayout: boolean;
}
