import { CommonModule } from '@angular/common';
import { Component, Input, OnChanges } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';

import { DicomWebService } from '../../core/dicomweb.service';
import { Instance, Series, Study } from '../../core/models';

type LayoutKey = '1x1' | '1x2' | '1x3' | '2x2';
type ViewportMode = 'stack' | 'mpr';

@Component({
  selector: 'app-study-detail',
  standalone: true,
  imports: [
    CommonModule,
    RouterLink,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatIconModule,
    MatProgressBarModule,
    MatTooltipModule
  ],
  templateUrl: './study-detail.component.html',
  styleUrl: './study-detail.component.scss'
})
export class StudyDetailComponent implements OnChanges {
  @Input() studyInstanceUid = '';

  study: Study | null = null;
  series: Series[] = [];
  firstInstances = new Map<string, Instance>();
  loading = false;
  error = '';

  layout: LayoutKey = '1x1';
  mode: ViewportMode = 'stack';

  readonly layouts: { key: LayoutKey; label: string; hint: string }[] = [
    { key: '1x1', label: '1 × 1', hint: 'Single viewport' },
    { key: '1x2', label: '1 × 2', hint: 'Two columns' },
    { key: '1x3', label: '1 × 3', hint: 'Three columns (MPR)' },
    { key: '2x2', label: '2 × 2', hint: 'Four panes (MPR)' }
  ];

  constructor(
    private readonly dicomWeb: DicomWebService,
    private readonly router: Router
  ) {}

  ngOnChanges(): void {
    if (this.studyInstanceUid) {
      void this.load();
    }
  }

  async load(): Promise<void> {
    this.loading = true;
    this.error = '';
    try {
      const [study, series, instances] = await Promise.all([
        this.dicomWeb.getStudy(this.studyInstanceUid),
        this.dicomWeb.searchSeries(this.studyInstanceUid),
        this.dicomWeb.searchInstances(this.studyInstanceUid)
      ]);

      this.study = study;
      this.series = series;
      this.firstInstances.clear();
      for (const instance of instances) {
        if (!this.firstInstances.has(instance.seriesInstanceUid)) {
          this.firstInstances.set(instance.seriesInstanceUid, instance);
        }
      }
    } catch (error) {
      this.error = `Could not load study: ${error}`;
    } finally {
      this.loading = false;
    }
  }

  thumbFor(series: Series): string | null {
    const instance = this.firstInstances.get(series.seriesInstanceUid);
    return instance
      ? this.dicomWeb.thumbUrl(instance.studyInstanceUid, instance.seriesInstanceUid, instance.sopInstanceUid)
      : null;
  }

  openSeries(series: Series): void {
    void this.router.navigate(['/viewer', series.studyInstanceUid, series.seriesInstanceUid], {
      queryParams: {
        layout: this.selectedLayout(),
        mode: this.mode
      }
    });
  }

  seriesLabel(series: Series): string {
    return series.seriesDescription || `Series ${series.seriesNumber ?? '?'}`;
  }

  private selectedLayout(): LayoutKey {
    if (this.mode === 'stack') {
      return '1x1';
    }
    return this.layout === '1x2' ? '1x2' : this.layout;
  }

  onModeChange(mode: ViewportMode): void {
    this.mode = mode;
    if (mode === 'stack') {
      this.layout = '1x1';
    } else if (this.layout === '1x1') {
      this.layout = '1x3';
    }
  }
}
