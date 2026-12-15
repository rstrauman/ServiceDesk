/** SVG files are imported as text (angular.json `loader: { ".svg": "text" }`), e.g. icons. */
declare module '*.svg' {
  const content: string;
  export default content;
}
