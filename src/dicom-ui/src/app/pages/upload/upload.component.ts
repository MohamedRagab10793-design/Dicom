import { CommonModule } from '@angular/common';
import { Component } from '@angular/core';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';

import { DicomWebService, StoreResult } from '../../core/dicomweb.service';

@Component({
  selector: 'app-upload',
  standalone: true,
  imports: [CommonModule, MatButtonModule, MatCardModule, MatIconModule, MatProgressBarModule],
  templateUrl: './upload.component.html',
  styleUrl: './upload.component.scss'
})
export class UploadComponent {
  files: File[] = [];
  uploading = false;
  dragging = false;
  error = '';
  result: StoreResult | null = null;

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
      this.result = await this.dicomWeb.store(this.files);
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
