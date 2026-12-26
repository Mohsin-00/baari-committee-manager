/** Where each slip sits in the bowl, back row first. */
const places: [x: number, y: number, turn: number][] = [
  [96, 58, -24], [132, 47, 12], [170, 45, -9], [208, 51, 22], [236, 62, -14],
  [80, 74, 15], [114, 68, -10], [150, 63, 20], [188, 66, -22], [222, 76, 9],
  [102, 86, -30], [138, 82, 6], [176, 84, -13], [208, 90, 28],
];

/** A bowl of folded slips, drawn like a doodle in the register. It says nothing the text doesn't, so it's hidden from screen readers. */
export function Bowl({ slips, shake }: { slips: number; shake: number }) {
  const shown = places.slice(Math.max(0, places.length - slips));
  return (
    <svg className="bowl" viewBox="0 0 320 210" aria-hidden="true">
      <ellipse className="bowl-shadow" cx="160" cy="198" rx="92" ry="8" />
      {/* A new key starts the wobble again for every shake. */}
      <g key={shake} className={shake > 0 ? 'bowl-body bowl-shake' : 'bowl-body'}>
        <ellipse className="bowl-inside" cx="160" cy="76" rx="132" ry="24" />
        {shown.map(([x, y, turn], index) => (
          <g key={index} transform={`translate(${x} ${y}) rotate(${turn})`}>
            <g className="bowl-slip" style={{ animationDelay: `${(index * 37) % 140}ms` }}>
              <rect x="-21" y="-14" width="42" height="28" rx="2.5" />
              <path d="M-13 -14 V14" className="slip-margin" />
              <path d="M-8 -5 H16 M-8 3 H12" className="slip-rule" />
            </g>
          </g>
        ))}
        <path className="bowl-front" d="M28 76 A132 24 0 0 0 292 76 C290 140 238 186 160 186 C82 186 30 140 28 76 Z" />
        <path className="bowl-band" d="M35 104 C70 126 250 126 285 104 M44 124 C84 148 236 148 276 124" />
        <path className="bowl-pattern" d="M62 118 l9 7 -4 10 -10 -6 z M98 129 l10 6 -3 10 -11 -5 z M137 135 l11 5 -1 10 -11 -3 z M183 135 l-11 5 1 10 11 -3 z M222 129 l-10 6 3 10 11 -5 z M258 118 l-9 7 4 10 10 -6 z" />
        <path className="bowl-foot" d="M122 183 C126 196 194 196 198 183" />
      </g>
    </svg>
  );
}
