export type Tool = 'pan' | 'measure' | 'area' | 'info' | 'markup';

export type View = 'dxf' | 'pdf';

export type ChangeKind = 'added' | 'deleted' | 'changed';

export interface Point {
  x: number;
  y: number;
}
