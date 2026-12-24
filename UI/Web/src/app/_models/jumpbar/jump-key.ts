export interface JumpKey {
    size: number;
    key: string;
    title: string;
    /** Position of the first item in the whole list. Only sent by the server */
    startIndex?: number;
}