import { Children, Fragment, type ReactNode } from 'react';

/** Short facts in a row. Each one stays in one piece, and the dot between two of them disappears where the line breaks. */
export function Facts({ children }: { children: ReactNode }) {
  const facts = Children.toArray(children).filter((fact) => fact !== '');
  return (
    <span className="line-detail facts-row">
      {facts.map((fact, index) => <Fragment key={index}>{index > 0 && ' '}<span>{fact}</span></Fragment>)}
    </span>
  );
}
