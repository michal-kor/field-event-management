import { Routes } from '@angular/router';
import { roleGuard } from './core/auth/role.guard';
import { LoginComponent } from './features/login/login.component';
import { DispatcherDashboardComponent } from './features/dispatcher/dispatcher-dashboard.component';
import { EventDetailsComponent } from './features/events/event-details.component';
import { TechnicianEventsComponent } from './features/technician/technician-events.component';

// A separate area per role. The guards are UX only - the server enforces every permission.
export const routes: Routes = [
  { path: 'login', component: LoginComponent },
  {
    path: 'dispatcher',
    canActivate: [roleGuard('Dispatcher')],
    children: [
      { path: '', component: DispatcherDashboardComponent },
      { path: 'events/:id', component: EventDetailsComponent }
    ]
  },
  {
    path: 'technician',
    canActivate: [roleGuard('Technician')],
    children: [
      { path: '', component: TechnicianEventsComponent },
      { path: 'events/:id', component: EventDetailsComponent }
    ]
  },
  { path: '', pathMatch: 'full', redirectTo: 'login' },
  { path: '**', redirectTo: 'login' }
];
