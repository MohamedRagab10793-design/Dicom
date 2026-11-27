import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';

import { DicomWebService, StudyQuery } from '../../core/dicomweb.service';
import { Study } from '../../core/models';

@Component({
  selector: 'app-studies',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    MatButtonModule,
    MatCardModule,
    MatChipsModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressBarModule
  ],
  templateUrl: './studies.component.html',
  styleUrl: './studies.component.scss'
})
export class StudiesComponent implements OnInit {
  filters: StudyQuery = {};
  studies: Study[] = [];
  thumbnails = new Map<string, string>();
  loading = false;
  error = '';

  constructor(
    private readonly dicomWeb: DicomWebService,
    private readonly router: Router
  ) {}

  ngOnInit(): void {
    void this.search();
  }

  async search(): Promise<void> {
    this.loading = true;
    this.error = '';
    try {
      this.studies = await this.dicomWeb.searchStudies({ ...this.filters, limit: 100 });
      this.loadThumbnails();
    } catch (error) {
      this.error = `Could not load studies: ${error}`;
    } finally {
      this.loading = false;
    }
  }

  clear(): void {
    this.filters = {};
    void this.search();
  }

  openStudy(study: Study): void {
    void this.router.navigate(['/studies', study.studyInstanceUid]);
  }

  thumbnailFor(study: Study): string | null {
    return this.thumbnails.get(study.studyInstanceUid) ?? null;
  }

  formatDate(value: string): string {
    if (!value || value.length !== 8) {
      return value || '—';
    }
    return `${value.slice(0, 4)}-${value.slice(4, 6)}-${value.slice(6, 8)}`;
  }

  trackByUid(_: number, study: Study): string {
    return study.studyInstanceUid;
  }

  private loadThumbnails(): void {
    for (const study of this.studies) {
      if (study.numInstances === 0 || this.thumbnails.has(study.studyInstanceUid)) {
        continue;
      }

      this.dicomWeb
        .searchInstances(study.studyInstanceUid)
        .then((instances) => {
          const first = instances[0];
          if (first) {
            this.thumbnails.set(
              study.studyInstanceUid,
              this.dicomWeb.thumbUrl(first.studyInstanceUid, first.seriesInstanceUid, first.sopInstanceUid)
            );
          }
        })
        .catch(() => {
          // A missing thumbnail should not hide the study row.
        });
    }
  }
}
