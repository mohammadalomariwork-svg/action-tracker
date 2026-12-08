import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, OnInit, afterNextRender, computed, inject, input, output, signal, viewChild,
} from '@angular/core';

import { WidgetCatalogItem } from '../../../models/dashboard-admin.model';
import { WidgetKey, WidgetSettingValues } from '../../../models/dashboard-widget.model';
import { PersonOption } from '../../../models/project-people.model';
import { PersonPickerComponent } from '../../../shared/components/person-picker/person-picker.component';
import { WidgetSettingsFormComponent } from '../../dashboard/widgets/widget-settings-form.component';
import { settingProblem, settingText } from '../../dashboard/widgets/widget-catalog';
import { CATEGORY_LABEL, DraftTarget, DraftWidget, spanLabel, titleProblem } from './dashboard-draft';
import { TargetPickerComponent } from './target-picker.component';

/**
 * One widget's settings (WO-2026-11 D-4): title, the widget's own settings from its catalogue schema
 * (`WidgetSettingsFormComponent`), workspace narrowing, audience (everyone on the dashboard, or chosen roles,
 * users and groups) and visible on / off. Works on a copy: Apply hands it back to the builder, Cancel or Esc
 * drops it — nothing is saved until the builder's Save. Parts follow the administrator's rights: title, settings,
 * narrowing and visibility need Edit, the audience Assign; a system dashboard's widgets are read-only.
 */
@Component({
  selector: 'app-widget-settings-drawer',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PersonPickerComponent, TargetPickerComponent, WidgetSettingsFormComponent],
  templateUrl: './widget-settings-drawer.component.html',
  styleUrl: './widget-settings-drawer.component.scss',
  host: { '(keydown)': 'onKeydown($event)' },
})
export class WidgetSettingsDrawerComponent implements OnInit {
  private readonly injector = inject(Injector);

  readonly widget        = input.required<DraftWidget>();
  readonly entry         = input<WidgetCatalogItem | null>(null);
  readonly position      = input(1);
  readonly canEdit       = input(false);
  readonly canAssign     = input(false);
  readonly lockedNote    = input<string | null>(null);
  /** What the widget can be narrowed to: the dashboard's workspaces, or every workspace when it has none. */
  readonly workspaceOptions = input<PersonOption[] | null>(null);
  readonly dashboardLinked  = input(false);
  /** Titles of workspaces by id (lower case), for the chips. */
  readonly workspaceNames   = input<ReadonlyMap<string, string>>(new Map());

  readonly applied = output<DraftWidget>();
  readonly closed  = output<void>();

  private readonly panel = viewChild.required<ElementRef<HTMLElement>>('panel');
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');

  readonly title      = signal('');
  readonly isVisible  = signal(true);
  readonly settings   = signal<WidgetSettingValues>({});
  readonly settingsValid = signal(true);
  readonly narrowing  = signal<PersonOption[]>([]);
  readonly audience   = signal<DraftTarget[]>([]);
  readonly everyone   = signal(true);
  readonly tried      = signal(false);

  readonly categoryLabel = computed(() => { const c = this.entry()?.category; return c ? CATEGORY_LABEL[c] : ''; });
  readonly catalogTitle  = computed(() => this.entry()?.title ?? this.widget().widgetKey);
  readonly key           = computed(() => this.widget().widgetKey as WidgetKey);
  readonly editFields    = computed(() => this.canEdit() && this.widget().inCatalog);
  readonly titleError    = computed(() => titleProblem(this.title()));
  readonly spanLabel     = spanLabel;
  readonly settingsText  = computed(() => {
    const fields = this.entry()?.settings ?? [];
    if (!fields.length) return 'This widget has no settings.';
    // WO-2026-12 F-6: values as words (On / Off, option labels); an invalid stored value reads as the default.
    return fields.map(f => {
      const stored = this.widget().settings[f.name];
      return stored != null && settingProblem(f, stored) === null
        ? `${f.label}: ${settingText(f, stored)}`
        : `${f.label}: ${settingText(f, f.default)} (default)`;
    }).join(' · ');
  });

  readonly audienceProblem = computed(() =>
    !this.everyone() && this.audience().length === 0 ? 'Choose at least one role, user or group, or show it to everyone on the dashboard.' : null);

  readonly problem = computed(() => this.titleError() ?? (this.settingsValid() ? null : 'Correct the widget settings.') ?? this.audienceProblem());

  ngOnInit(): void {
    const w = this.widget();
    this.title.set(w.title);
    this.isVisible.set(w.isVisible);
    this.settings.set({ ...w.settings });
    this.audience.set([...w.audience]);
    this.everyone.set(w.audience.length === 0);
    this.narrowing.set(w.workspaceIds.map(id => ({ userId: id, fullName: this.workspaceNames().get(id.toLowerCase()) ?? 'Workspace' })));
    afterNextRender(() => this.heading().nativeElement.focus(), { injector: this.injector });
  }

  setEveryone(on: boolean): void {
    this.everyone.set(on);
  }

  apply(): void {
    this.tried.set(true);
    if (this.problem()) return;
    const w = this.widget();
    this.applied.emit({
      ...w,
      title: this.editFields() ? this.title() : w.title,
      isVisible: this.editFields() ? this.isVisible() : w.isVisible,
      settings: this.editFields() ? { ...this.settings() } : w.settings,
      workspaceIds: this.editFields() ? this.narrowing().map(p => p.userId) : w.workspaceIds,
      audience: this.canAssign() ? (this.everyone() ? [] : this.audience()) : w.audience,
    });
  }

  close(): void {
    this.closed.emit();
  }

  /** Esc closes (a picker's own Esc closes only its list); Tab stays inside the panel. */
  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape' && !event.defaultPrevented) {
      event.preventDefault();
      this.close();
      return;
    }
    if (event.key !== 'Tab') return;
    const focusable = [...this.panel().nativeElement.querySelectorAll<HTMLElement>(
      'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])')]
      .filter(el => el.offsetParent !== null);
    if (!focusable.length) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  }
}
