import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * WO-2026-12 F-1: "Risk" or "Issue" on a risk register row (register, risk page). Text in --t1
 * on a light tint (4.5:1 in both themes); the icon carries the tone — risk = --accent shield
 * (may happen), issue = --err octagon (has happened). Any other value reads "Risk", as the API
 * treats rows from before F-1.
 */
@Component({
  selector: 'app-risk-kind-badge',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="rk-badge" [class.rk-badge--issue]="isIssue()">
      <i class="bi" [class.bi-exclamation-octagon-fill]="isIssue()" [class.bi-shield-exclamation]="!isIssue()" aria-hidden="true"></i>{{ isIssue() ? 'Issue' : 'Risk' }}
    </span>
  `,
  styles: [`
    :host { display: inline-block; }
    .rk-badge {
      display: inline-flex;
      align-items: center;
      gap: 0.3rem;
      padding: 0.1rem 0.5rem;
      border-radius: 999px;
      font-size: 0.75rem;
      font-weight: 600;
      white-space: nowrap;
      color: var(--t1);
      background: rgba(var(--ar), 0.1);
      border: 1px solid rgba(var(--ar), 0.4);
      i { color: var(--accent); }
    }
    .rk-badge--issue {
      background: rgba(var(--errr), 0.1);
      border-color: rgba(var(--errr), 0.45);
      i { color: var(--err); }
    }
    @media print {
      .rk-badge { color: #222; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
    }
  `],
})
export class RiskKindBadgeComponent {
  readonly kind = input<string | null | undefined>('Risk');
  readonly isIssue = computed(() => this.kind() === 'Issue');
}
