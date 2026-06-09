import { Routes } from '@angular/router';
import { testSuiteGuard } from '../../core/guards/scenario-permissions.guard';

export const TEST_SUITE_ROUTES: Routes = [
  {
    path: '',
    canActivate: [testSuiteGuard],
    data: { breadcrumb: 'List' },
    loadComponent: () => import('./pages/test-suites-list-page.component')
      .then(m => m.TestSuitesListPageComponent)
  },
  {
    path: 'builder/:suiteId',
    canActivate: [testSuiteGuard],
    data: { breadcrumb: 'Builder' },
    loadComponent: () => import('./pages/test-suite-builder-page/test-suite-builder-page.component')
      .then(m => m.TestSuiteBuilderPageComponent)
  }
];