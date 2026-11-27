import { CommonModule } from '@angular/common';
import { Component, ElementRef, Input, OnChanges, ViewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSliderModule } from '@angular/material/slider';

import { DicomWebService } from '../../core/dicomweb.service';
import { Instance, Series } from '../../core/models';

@Component({
  selector: 'app-viewer',
  standalone: true,
  imports: [
    CommonModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatProgressBarModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatSliderModule
  ],
  templateUrl: './viewer.component.html',
  styleUrl: './viewer.component.scss'
})
export class ViewerPageComponent implements OnChanges {
  @Input() studyInstanceUid = '';
  @Input() seriesInstanceUid = '';

  @ViewChild('dicomCanvas') canvasRef?: ElementRef<HTMLCanvasElement>;

  series: Series[] = [];
  instances: Instance[] = [];
  selectedSeriesUid = '';
  currentIndex = 0;
  zoom = 1;
  loading = true;
  error = '';

  constructor(
    private readonly dicomWeb: DicomWebService,
    private readonly router: Router
  ) {}

  async ngOnChanges(): Promise<void> {
    if (!this.studyInstanceUid || !this.seriesInstanceUid) {
      return;
    }

    this.selectedSeriesUid = this.seriesInstanceUid;
    this.error = '';
    this.loading = true;

    try {
      const [seriesList, instances] = await Promise.all([
        this.series.length === 0 || this.series[0].studyInstanceUid !== this.studyInstanceUid
          ? this.dicomWeb.searchSeries(this.studyInstanceUid)
          : Promise.resolve(this.series),
        this.dicomWeb.searchSeriesInstances(this.studyInstanceUid, this.seriesInstanceUid)
      ]);

      this.series = seriesList;
      this.instances = instances.sort((a, b) => (a.instanceNumber ?? 0) - (b.instanceNumber ?? 0));
      this.currentIndex = 0;
      this.zoom = 1;

      if (this.instances.length > 0) {
        setTimeout(() => this.drawCurrentSlice());
      }
    } catch (err: any) {
      this.error = `Could not load series instances: ${err?.message ?? err}`;
    } finally {
      this.loading = false;
    }
  }

  currentSeries(): Series | null {
    return this.series.find((item) => item.seriesInstanceUid === this.selectedSeriesUid) ?? null;
  }

  switchSeries(seriesInstanceUid: string): void {
    void this.router.navigate(['/viewer', this.studyInstanceUid, seriesInstanceUid]);
  }

  onSliceChange(index: number): void {
    if (index < 0 || index >= this.instances.length) {
      return;
    }
    this.currentIndex = index;
    this.drawCurrentSlice();
  }

  onWheel(event: WheelEvent): void {
    if (this.instances.length <= 1) {
      return;
    }
    event.preventDefault();
    const delta = event.deltaY > 0 ? 1 : -1;
    const next = Math.min(Math.max(0, this.currentIndex + delta), this.instances.length - 1);
    if (next !== this.currentIndex) {
      this.onSliceChange(next);
    }
  }

  adjustZoom(delta: number): void {
    this.zoom = Math.min(Math.max(0.25, +(this.zoom + delta).toFixed(2)), 4);
    this.drawCurrentSlice();
  }

  resetView(): void {
    this.zoom = 1;
    this.drawCurrentSlice();
  }

  private drawCurrentSlice(): void {
    const canvas = this.canvasRef?.nativeElement;
    const instance = this.instances[this.currentIndex];
    if (!canvas || !instance) {
      return;
    }

    const ctx = canvas.getContext('2d');
    if (!ctx) {
      return;
    }

    const url = `${this.dicomWeb.root}/studies/${encodeURIComponent(this.studyInstanceUid)}/series/${encodeURIComponent(this.seriesInstanceUid)}/instances/${encodeURIComponent(instance.sopInstanceUid)}/rendered`;
    const img = new Image();
    img.onload = () => {
      canvas.width = img.naturalWidth;
      canvas.height = img.naturalHeight;
      ctx.clearRect(0, 0, canvas.width, canvas.height);
      ctx.save();
      ctx.translate(canvas.width / 2, canvas.height / 2);
      ctx.scale(this.zoom, this.zoom);
      ctx.drawImage(img, -img.naturalWidth / 2, -img.naturalHeight / 2);
      ctx.restore();
    };
    img.onerror = () => {
      this.error = `Failed to render slice ${this.currentIndex + 1}`;
    };
    img.src = url;
  }
}
