import { CircleAlert } from 'lucide-react';
import type { Review } from '../../api/types';
import { useI18n } from '../../i18n';
import { useCommittee } from './context';

/** Points out a picture or transaction number that was already used for another payment. */
export function Repeats({ review }: { review: Review }) {
  const { book } = useCommittee();
  const { t } = useI18n();
  return review.repeats.map((repeat) => (
    <span key={`${repeat.sameFile}-${repeat.memberId}-${repeat.round}`} className="line-warning">
      <CircleAlert aria-hidden="true" />
      {(repeat.sameFile ? t.round.sameFile : t.round.sameReference)(book.member(repeat.memberId).name, repeat.round)}
    </span>
  ));
}
