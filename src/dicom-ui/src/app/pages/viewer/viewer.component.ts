import { CommonModule } from '@angular/common';
import { Component, ElementRef, HostListener, Input, OnChanges, OnDestroy, ViewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSliderModule } from '@angular/material/slider';
import { MatTooltipModule } from '@angular/material/tooltip';

import { DicomWebService } from '../../core/dicomweb.service';
import { Instance, Series } from '../../core/models';

export type ViewerTool = 'wl' | 'pan' | 'zoom' | 'length';

export interface WindowPreset {
  label: string;
  center: number | null;
  width: number | null;
}

interface MeasurementLine {
  x1: number;
  y1: number;
  x2: number;
  y2: number;
}

@Component({
  selector: 'app-viewer',
  standalone: true,
  imports: [
    CommonModule,
    RouterLink,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatMenuModule,
    MatProgressBarModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatSliderModule,
    MatTooltipModule
  ],
  templateUrl: './viewer.component.html',
  styleUrl: './viewer.component.scss'
})
export class ViewerPageComponent implements OnChanges, OnDestroy {
  @Input() studyInstanceUid = '';
  @Input() seriesInstanceUid = '';

  @ViewChild('dicomCanvas') canvasRef?: ElementRef<HTMLCanvasElement>;

  series: Series[] = [];
  instances: Instance[] = [];
  selectedSeriesUid = '';
  currentIndex = 0;

  // OHIF-style viewer state
  activeTool: ViewerTool = 'wl';
  zoom = 1;
  panX = 0;
  panY = 0;
  rotation = 0; // degrees: 0, 90, 180, 270
  flipH = false;
  flipV = false;
  inverted = false;
  windowCenter: number | null = null;
  windowWidth: number | null = null;

  // Cine playback
  cinePlaying = false;
  private cineTimer?: ReturnType<typeof setInterval>;

  // Measurements (in image pixel coordinates)
  measurements: MeasurementLine[] = [];
  private activeLine: MeasurementLine | null = null;

  // Pointer drag state
  private isDragging = false;
  private lastPointerX = 0;
  private lastPointerY = 0;
  private currentImage?: HTMLImageElement;
  private loadedUrl = '';

  readonly windowPresets: WindowPreset[] = [
    { label: 'Default (DICOM)', center: null, width: null },
    { label: 'CT Abdomen (40 / 400)', center: 40, width: 400 },
    { label: 'CT Lung (-600 / 1500)', center: -600, width: 1500 },
    { label: 'CT Bone (300 / 1500)', center: 300, width: 1500 },
    { label: 'CT Brain (40 / 80)', center: 40, width: 80 },
    { label: 'CT Soft Tissue (50 / 350)', center: 50, width: 350 }
  ];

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

    this.stopCine();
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
      this.resetView();

      if (this.instances.length > 0) {
        setTimeout(() => this.loadAndDrawSlice());
      }
    } catch (err: any) {
      this.error = `Could not load series instances: ${err?.message ?? err}`;
    } finally {
      this.loading = false;
    }
  }

  ngOnDestroy(): void {
    this.stopCine();
  }

  @HostListener('window:keydown', ['$event'])
  onKeyDown(event: KeyboardEvent): void {
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown') {
      this.onSliceChange(this.currentIndex + 1);
    } else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') {
      this.onSliceChange(this.currentIndex - 1);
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
    this.loadAndDrawSlice();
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

  applyWindowPreset(preset: WindowPreset): void {
    this.windowCenter = preset.center;
    this.windowWidth = preset.width;
    this.loadAndDrawSlice(true);
  }

  adjustZoom(delta: number): void {
    this.zoom = Math.min(Math.max(0.25, +(this.zoom + delta).toFixed(2)), 5);
    this.redraw();
  }

  rotate(degrees: number): void {
    this.rotation = (this.rotation + degrees + 360) % 360;
    this.redraw();
  }

  toggleFlipH(): void {
    this.flipH = !this.flipH;
    this.redraw();
  }

  toggleFlipV(): void {
    this.flipV = !this.flipV;
    this.redraw();
  }

  toggleInvert(): void {
    this.inverted = !this.inverted;
    this.redraw();
  }

  toggleCine(): void {
    if (this.cinePlaying) {
      this.stopCine();
    } else if (this.instances.length > 1) {
      this.cinePlaying = true;
      this.cineTimer = setInterval(() => {
        const next = (this.currentIndex + 1) % this.instances.length;
        this.onSliceChange(next);
      }, 350);
    }
  }

  clearMeasurements(): void {
    this.measurements = [];
    this.activeLine = null;
    this.redraw();
  }

  resetView(): void {
    this.zoom = 1;
    this.panX = 0;
    this.panY = 0;
    this.rotation = 0;
    this.flipH = false;
    this.flipV = false;
    this.inverted = false;
    this.windowCenter = null;
    this.windowWidth = null;
    this.measurements = [];
    this.activeLine = null;
    this.loadAndDrawSlice(true);
  }

  onPointerDown(event: PointerEvent): void {
    const canvas = this.canvasRef?.nativeElement;
    if (!canvas) {
      return;
    }
    canvas.setPointerCapture(event.pointerId);
    this.isDragging = true;
    this.lastPointerX = event.clientX;
    this.lastPointerY = event.clientY;

    if (this.activeTool === 'length') {
      const pt = this.clientToCanvas(event.clientX, event.clientY);
      this.activeLine = { x1: pt.x, y1: pt.y, x2: pt.x, y2: pt.y };
    }
  }

  onPointerMove(event: PointerEvent): void {
    if (!this.isDragging) {
      return;
    }
    const dx = event.clientX - this.lastPointerX;
    const dy = event.clientY - this.lastPointerY;
    this.lastPointerX = event.clientX;
    this.lastPointerY = event.clientY;

    if (this.activeTool === 'pan') {
      this.panX += dx;
      this.panY += dy;
      this.redraw();
    } else if (this.activeTool === 'zoom') {
      this.zoom = Math.min(Math.max(0.25, +(this.zoom - dy * 0.005).toFixed(2)), 5);
      this.redraw();
    } else if (this.activeTool === 'length' && this.activeLine) {
      const pt = this.clientToCanvas(event.clientX, event.clientY);
      this.activeLine.x2 = pt.x;
      this.activeLine.y2 = pt.y;
      this.redraw();
    } else if (this.activeTool === 'wl') {
      const c = this.windowCenter ?? 40;
      const w = this.windowWidth ?? 400;
      this.windowWidth = Math.max(1, Math.round(w + dx * 2));
      this.windowCenter = Math.round(c + dy * 2);
    }
  }

  onPointerUp(event: PointerEvent): void {
    if (!this.isDragging) {
      return;
    }
    this.isDragging = false;
    this.canvasRef?.nativeElement.releasePointerCapture(event.pointerId);

    if (this.activeTool === 'length' && this.activeLine) {
      this.measurements.push(this.activeLine);
      this.activeLine = null;
      this.redraw();
    } else if (this.activeTool === 'wl') {
      this.loadAndDrawSlice(true);
    }
  }

  private stopCine(): void {
    this.cinePlaying = false;
    if (this.cineTimer) {
      clearInterval(this.cineTimer);
      this.cineTimer = undefined;
    }
  }

  private clientToCanvas(clientX: number, clientY: number): { x: number; y: number } {
    const canvas = this.canvasRef?.nativeElement;
    if (!canvas) {
      return { x: 0, y: 0 };
    }
    const rect = canvas.getBoundingClientRect();
    return {
      x: ((clientX - rect.left) / rect.width) * canvas.width,
      y: ((clientY - rect.top) / rect.height) * canvas.height
    };
  }

  private buildRenderedUrl(sopInstanceUid: string): string {
    const base = `${this.dicomWeb.root}/studies/${encodeURIComponent(this.studyInstanceUid)}/series/${encodeURIComponent(this.seriesInstanceUid)}/instances/${encodeURIComponent(sopInstanceUid)}/rendered`;
    if (this.windowCenter !== null && this.windowWidth !== null) {
      return `${base}?windowCenter=${this.windowCenter}&windowWidth=${this.windowWidth}`;
    }
    return base;
  }

  private loadAndDrawSlice(forceReload = false): void {
    const instance = this.instances[this.currentIndex];
    if (!instance) {
      return;
    }

    const url = this.buildRenderedUrl(instance.sopInstanceUid);
    if (!forceReload && url === this.loadedUrl && this.currentImage) {
      this.redraw();
      return;
    }

    this.loadedUrl = url;
    const img = new Image();
    img.onload = () => {
      this.currentImage = img;
      this.redraw();
    };
    img.onerror = () => {
      this.error = `Failed to render slice ${this.currentIndex + 1}`;
    };
    img.src = url;
  }

  private redraw(): void {
    const canvas = this.canvasRef?.nativeElement;
    const img = this.currentImage;
    if (!canvas || !img) {
      return;
    }

    const ctx = canvas.getContext('2d');
    if (!ctx) {
      return;
    }

    canvas.width = img.naturalWidth;
    canvas.height = img.naturalHeight;
    ctx.clearRect(0, 0, canvas.width, canvas.height);

    ctx.save();
    ctx.filter = this.inverted ? 'invert(1)' : 'none';
    ctx.translate(canvas.width / 2 + this.panX, canvas.height / 2 + this.panY);
    ctx.rotate((this.rotation * Math.PI) / 180);
    ctx.scale(this.zoom * (this.flipH ? -1 : 1), this.zoom * (this.flipV ? -1 : 1));
    ctx.drawImage(img, -img.naturalWidth / 2, -img.naturalHeight / 2);
    ctx.restore();

    // Draw measurement lines
    const allLines = this.activeLine ? [...this.measurements, this.activeLine] : this.measurements;
    if (allLines.length > 0) {
      ctx.save();
      ctx.strokeStyle = '#00e5ff';
      ctx.fillStyle = '#00e5ff';
      ctx.lineWidth = 2;
      ctx.font = '14px monospace';
      for (const line of allLines) {
        ctx.beginPath();
        ctx.moveTo(line.x1, line.y1);
        ctx.lineTo(line.x2, line.y2);
        ctx.stroke();

        const distPx = Math.hypot(line.x2 - line.x1, line.y2 - line.y1).toFixed(1);
        ctx.fillText(`${distPx} px`, (line.x1 + line.x2) / 2 + 6, (line.y1 + line.y2) / 2 - 6);
      }
      ctx.restore();
    }
  }
}
