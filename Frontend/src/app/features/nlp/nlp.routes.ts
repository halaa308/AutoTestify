import { Routes } from '@angular/router';
import { nlpGuard } from '../../core/guards/scenario-permissions.guard';

export const NLP_ROUTES: Routes = [
  {
    path: '',
    redirectTo: 'action-mappings',
    pathMatch: 'full'
  },
  {
    path: 'action-mappings',
    canActivate: [nlpGuard],
    loadComponent: () => import('./pages/nlp-action-mappings-page/nlp-action-mappings-page.component')
      .then(m => m.NlpActionMappingsPageComponent)
  },
  {
    path: 'gherkin-parser',
    canActivate: [nlpGuard],
    loadComponent: () => import('./pages/gherkin-parser-page/gherkin-parser-page.component')
      .then(m => m.GherkinParserPageComponent)
  },
  {
    path: 'scenario-analysis/:id',
    canActivate: [nlpGuard],
    loadComponent: () => import('./pages/scenario-analysis-page/scenario-analysis-page.component')
      .then(m => m.ScenarioAnalysisPageComponent)
  }
];