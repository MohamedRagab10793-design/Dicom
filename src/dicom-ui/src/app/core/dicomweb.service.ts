import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { DicomDataset, Instance, Series, Study } from './models';

export interface StudyQuery {
  patientName?: string;
  patientId?: string;
  accessionNumber?: string;
  studyDate?: string;
  modalitiesInStudy?: string;
  studyInstanceUid?: string;
  limit?: number;
  offset?: number;
}

export interface StoreResult {
  stored: number;
  failed: number;
  raw: DicomDataset;
}

/**
 * Thin client for the DICOMweb endpoints exposed by Dicom.Api.
 *
 * The root is absolute on purpose: NgCornerstone builds image IDs such as
 * `wadors:http://host/dicomweb/studies/...`, which the WADO loader fetches directly.
 */
@Injectable({ providedIn: 'root' })
export class DicomWebService {
  readonly root = `${window.location.origin}/dicomweb`;

  constructor(private readonly http: HttpClient) {}

  async searchStudies(query: StudyQuery = {}): Promise<Study[]> {
    const params = this.toParams({
      PatientName: query.patientName,
      PatientID: query.patientId,
      AccessionNumber: query.accessionNumber,
      StudyDate: query.studyDate,
      ModalitiesInStudy: query.modalitiesInStudy,
      StudyInstanceUID: query.studyInstanceUid,
      limit: query.limit,
      offset: query.offset
    });

    const datasets = await firstValueFrom(
      this.http.get<DicomDataset[]>(`${this.root}/studies`, { params })
    );
    return datasets.map(toStudy);
  }

  async getStudy(studyInstanceUid: string): Promise<Study | null> {
    const datasets = await firstValueFrom(
      this.http.get<DicomDataset[]>(`${this.root}/studies/${studyInstanceUid}`, {
        params: new HttpParams().set('includefield', 'all'),
        headers: { Accept: 'application/dicom+json' }
      })
    );
    return datasets.length > 0 ? toStudy(datasets[0]) : null;
  }

  async searchSeries(studyInstanceUid: string): Promise<Series[]> {
    const datasets = await firstValueFrom(
      this.http.get<DicomDataset[]>(`${this.root}/studies/${studyInstanceUid}/series`)
    );
    return datasets.map(toSeries);
  }

  async searchInstances(studyInstanceUid: string): Promise<Instance[]> {
    const datasets = await firstValueFrom(
      this.http.get<DicomDataset[]>(`${this.root}/studies/${studyInstanceUid}/instances`)
    );
    return datasets.map(toInstance);
  }

  async searchSeriesInstances(studyInstanceUid: string, seriesInstanceUid: string): Promise<Instance[]> {
    const datasets = await firstValueFrom(
      this.http.get<DicomDataset[]>(
        `${this.root}/studies/${studyInstanceUid}/series/${seriesInstanceUid}/instances`
      )
    );
    return datasets.map(toInstance);
  }

  thumbUrl(studyInstanceUid: string, seriesInstanceUid: string, sopInstanceUid: string): string {
    return (
      `${this.root}/studies/${studyInstanceUid}/series/${seriesInstanceUid}` +
      `/instances/${sopInstanceUid}/thumbnail?quality=80`
    );
  }

  renderedUrl(studyInstanceUid: string, seriesInstanceUid: string, sopInstanceUid: string, viewport = 512): string {
    return (
      `${this.root}/studies/${studyInstanceUid}/series/${seriesInstanceUid}` +
      `/instances/${sopInstanceUid}/rendered?viewport=${viewport}&quality=90`
    );
  }

  /** STOW-RS with a hand-built multipart/related body (application/dicom parts). */
  async store(files: File[], compressionType?: string): Promise<StoreResult> {
    const boundary = `----dicomweb${Date.now().toString(16)}${Math.random().toString(16).slice(2)}`;
    const parts: BlobPart[] = [];
    const crlf = '\r\n';

    for (const file of files) {
      parts.push(
        `--${boundary}${crlf}` +
          `Content-Type: application/dicom${crlf}` +
          `Content-Disposition: form-data; name="file"; filename="${file.name}"${crlf}${crlf}`
      );
      parts.push(file);
      parts.push(crlf);
    }
    parts.push(`--${boundary}--${crlf}`);

    const body = new Blob(parts, { type: 'application/dicom' });
    let url = `${this.root}/studies`;
    if (compressionType && compressionType !== 'None') {
      url += `?compressionType=${encodeURIComponent(compressionType)}`;
    }
    const response = await firstValueFrom(
      this.http.post<DicomDataset>(url, body, {
        headers: {
          'Content-Type': `multipart/related; type="application/dicom"; boundary=${boundary}`
        }
      })
    );

    const referenced = response['00081199']?.Value?.length ?? 0;
    const failed = response['00081198']?.Value?.length ?? 0;
    return { stored: referenced, failed, raw: response };
  }

  private toParams(values: Record<string, string | number | undefined>): HttpParams {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(values)) {
      if (value !== undefined && value !== null && `${value}`.length > 0) {
        params = params.set(key, `${value}`);
      }
    }
    return params;
  }
}

// --------------------------------------------------------------- DICOM JSON helpers

const text = (dataset: DicomDataset, tag: string): string => {
  const value = dataset[tag]?.Value?.[0];
  if (value === undefined || value === null) {
    return '';
  }
  if (typeof value === 'object') {
    return value.Alphabetic ?? '';
  }
  return `${value}`.trim();
};

const number = (dataset: DicomDataset, tag: string): number | null => {
  const value = dataset[tag]?.Value?.[0];
  if (value === undefined || value === null) {
    return null;
  }
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
};

const texts = (dataset: DicomDataset, tag: string): string[] =>
  (dataset[tag]?.Value ?? []).map((value) => (typeof value === 'object' ? value.Alphabetic ?? '' : `${value}`));

export const toStudy = (dataset: DicomDataset): Study => ({
  studyInstanceUid: text(dataset, '0020000D'),
  patientName: text(dataset, '00100010'),
  patientId: text(dataset, '00100020'),
  patientBirthDate: text(dataset, '00100030'),
  patientSex: text(dataset, '00100040'),
  studyDate: text(dataset, '00080020'),
  studyTime: text(dataset, '00080030'),
  accessionNumber: text(dataset, '00080050'),
  studyId: text(dataset, '00200010'),
  studyDescription: text(dataset, '00081030'),
  modalities: texts(dataset, '00080061'),
  numSeries: number(dataset, '00201206') ?? 0,
  numInstances: number(dataset, '00201208') ?? 0
});

export const toSeries = (dataset: DicomDataset): Series => ({
  seriesInstanceUid: text(dataset, '0020000E'),
  studyInstanceUid: text(dataset, '0020000D'),
  seriesNumber: number(dataset, '00200011'),
  seriesDescription: text(dataset, '0008103E'),
  modality: text(dataset, '00080060'),
  bodyPartExamined: text(dataset, '00180015'),
  numInstances: number(dataset, '00201209') ?? 0
});

export const toInstance = (dataset: DicomDataset): Instance => ({
  sopInstanceUid: text(dataset, '00080018'),
  seriesInstanceUid: text(dataset, '0020000E'),
  studyInstanceUid: text(dataset, '0020000D'),
  sopClassUid: text(dataset, '00080016'),
  instanceNumber: number(dataset, '00200013'),
  rows: number(dataset, '00280010'),
  columns: number(dataset, '00280011'),
  numberOfFrames: number(dataset, '00280008')
});
