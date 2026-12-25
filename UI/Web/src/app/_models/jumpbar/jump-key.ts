import {JumpKeyKind} from './jump-key-kind';

export interface JumpKey {
    size: number;
    key: string;
    title: string;
    /** Position of the first item in the whole list. Only sent by the server */
    startIndex?: number;
    /** Only on page numbers: how many pages there are */
    pageCount?: number;
    /** Only sent by the server. Letters when left out */
    kind?: JumpKeyKind;
}