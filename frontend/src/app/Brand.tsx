/** Eight people sitting in a circle, and the one whose turn it is. */
export function Ring({ size = 30 }: { size?: number }) {
  return (
    <svg viewBox="0 0 32 32" width={size} height={size} aria-hidden="true">
      {Array.from({ length: 8 }, (_, seat) => {
        const angle = (seat * Math.PI) / 4 - Math.PI / 2;
        const mine = seat === 1;
        return <circle key={seat} cx={16 + 11.4 * Math.cos(angle)} cy={16 + 11.4 * Math.sin(angle)} r={mine ? 4.2 : 2.3} fill={mine ? 'var(--late-mark)' : 'var(--pen)'} />;
      })}
    </svg>
  );
}
