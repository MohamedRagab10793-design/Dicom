/** Minimal typing for DICOM JSON (PS3.18 F). */
export interface DicomElement {
  vr?: string;
  Value?: any[];
  BulkDataURI?: string;
  InlineBinary?: string;
}

export type DicomDataset = Record<string, DicomElement>;

export interface Study {
  studyInstanceUid: string;
  patientName: string;
  patientId: string;
  patientBirthDate: string;
  patientSex: string;
  studyDate: string;
  studyTime: string;
  accessionNumber: string;
  studyId: string;
  studyDescription: string;
  modalities: string[];
  numSeries: number;
  numInstances: number;
}

export interface Series {
  seriesInstanceUid: string;
  studyInstanceUid: string;
  seriesNumber: number | null;
  seriesDescription: string;
  modality: string;
  bodyPartExamined: string;
  numInstances: number;
}

export interface Instance {
  sopInstanceUid: string;
  seriesInstanceUid: string;
  studyInstanceUid: string;
  sopClassUid: string;
  instanceNumber: number | null;
  rows: number | null;
  columns: number | null;
  numberOfFrames: number | null;
}
