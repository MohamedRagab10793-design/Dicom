import { CommonModule } from '@angular/common';
import { Component } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';

import { DicomWebService, StoreResult } from '../../core/dicomweb.service';

export interface CompressionOption {
  value: string;
  label: string;
  hint: string;
  lossless: boolean;
}

@Component({
  selector: 'app-upload',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatProgressBarModule,
    MatSelectModule,
    MatTooltipModule
  ],
  templateUrl: './upload.component.html',
  styleUrl: './upload.component.scss'
})
export class UploadComponent {
  files: File[] = [];
  uploading = false;
  dragging = false;
  error = '';
  result: StoreResult | null = null;
  selectedCompression = 'None';

  readonly compressionOptions: CompressionOption[] = [
    { value: 'None',               label: 'None (store as-is)',          hint: 'No compression applied. File is stored with its original transfer syntax.',          lossless: true  },
    { value: 'JpegLsLossless',     label: 'JPEG-LS Lossless',            hint: 'Fast lossless compression optimized for medical images. Best choice for CT/MR.',     lossless: true  },
    { value: 'Jpeg2000Lossless',   label: 'JPEG 2000 Lossless',          hint: 'High compression ratio with no quality loss. Widely supported standard.',            lossless: true  },
    { value: 'Htj2kLossless',      label: 'HTJ2K Lossless',              hint: 'High-Throughput JPEG 2000 — faster encode/decode than standard J2K.',               lossless: true  },
    { value: 'RleLossless',        label: 'RLE Lossless',                hint: 'Simple run-length encoding. Fast but modest compression ratio.',                     lossless: true  },
    { value: 'JpegLossless',       label: 'JPEG Lossless (P14)',         hint: 'JPEG lossless process 14. Supported by most PACS systems.',                          lossless: true  },
    { value: 'JpegLosslessSv1',    label: 'JPEG Lossless SV1 (P14 SV1)',hint: 'JPEG lossless process 14, selection value 1.',                                      lossless: true  },
    { value: 'Jpeg2000Lossy',      label: 'JPEG 2000 Lossy',             hint: 'High compression with minor quality loss. Good for archiving secondary captures.',   lossless: false },
    { value: 'JpegLsNearLossless', label: 'JPEG-LS Near-Lossless',       hint: 'Near-lossless JPEG-LS with configurable error tolerance.',                           lossless: false },
    { value: 'JpegBaseline8Bit',   label: 'JPEG Baseline (8-bit)',       hint: 'Standard JPEG lossy — highest compression, widest compatibility, quality loss.',     lossless: false },
  ];

  constructor(
    private readonly dicomWeb: DicomWebService,
    private readonly router: Router
  ) {}

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    if (input.files) {
      this.addFiles(Array.from(input.files));
      input.value = '';
    }
  }

  onDragOver(event: DragEvent): void {
    event.preventDefault();
    this.dragging = true;
  }

  onDragLeave(event: DragEvent): void {
    event.preventDefault();
    this.dragging = false;
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    this.dragging = false;
    if (event.dataTransfer?.files) {
      this.addFiles(Array.from(event.dataTransfer.files));
    }
  }

  remove(index: number): void {
    this.files.splice(index, 1);
  }

  clear(): void {
    this.files = [];
    this.result = null;
    this.error = '';
  }

  async upload(): Promise<void> {
    if (this.files.length === 0) {
      return;
    }

    this.uploading = true;
    this.error = '';
    this.result = null;
    try {
      this.result = await this.dicomWeb.store(this.files, this.selectedCompression);
      this.files = [];
    } catch (error) {
      this.error = `Upload failed: ${error}`;
    } finally {
      this.uploading = false;
    }
  }

  browseStudies(): void {
    void this.router.navigate(['/studies']);
  }

  formatSize(bytes: number): string {
    if (bytes < 1024) {
      return `${bytes} B`;
    }
    if (bytes < 1024 * 1024) {
      return `${(bytes / 1024).toFixed(1)} KB`;
    }
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  }

  get selectedOption(): CompressionOption {
    return this.compressionOptions.find(o => o.value === this.selectedCompression) ?? this.compressionOptions[0];
  }

  private addFiles(incoming: File[]): void {
    this.result = null;
    this.error = '';
    for (const file of incoming) {
      if (!this.files.some((existing) => existing.name === file.name && existing.size === file.size)) {
        this.files.push(file);
      }
    }
  }
}
