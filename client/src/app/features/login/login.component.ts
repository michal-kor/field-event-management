import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  template: `
    <div class="card login">
      <h1>Field Event Management</h1>
      <form (ngSubmit)="submit()">
        <label>User name <input name="userName" [(ngModel)]="userName" autocomplete="username" required /></label>
        <label>Password <input name="password" type="password" [(ngModel)]="password" autocomplete="current-password" required /></label>
        @if (error()) { <p class="error">{{ error() }}</p> }
        <button type="submit" [disabled]="busy()">Sign in</button>
      </form>
      <p class="muted small">Demo users: <b>dispatcher</b>, <b>tech1</b>, <b>tech2</b> &middot; password <b>Pass123!</b></p>
    </div>
  `
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  // Signals bound with [(ngModel)] - fits zoneless change detection.
  // (Angular 21 Signal Forms were considered, but they are still experimental in v21.)
  readonly userName = signal('');
  readonly password = signal('');
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);

  async submit(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const user = await this.auth.login(this.userName(), this.password());
      const home = this.auth.homeRoute(user.role);
      const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');
      await this.router.navigateByUrl(returnUrl && returnUrl.startsWith(home) ? returnUrl : home);
    } catch {
      this.error.set('Invalid user name or password.');
    } finally {
      this.busy.set(false);
    }
  }
}
