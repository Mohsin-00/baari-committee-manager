import { useLocation, useNavigate, useSearchParams } from 'react-router';
import type { Installment } from '../../api/types';
import { useCommittee } from './context';

/**
 * The open payment is part of the address, so a notification can link to it and the back button closes it.
 * `page` gives the address of the page behind the dialog, for a payment of that round.
 */
export function useOpenPayment(page: (round: number) => string, mine?: Installment) {
  const { c } = useCommittee();
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const location = useLocation();
  const wanted = params.get('open') === 'mine' ? mine?.id : params.get('payment');
  const opened = c.installments.find((payment) => payment.id === wanted);

  return {
    opened,
    open: ({ id, round }: Pick<Installment, 'id' | 'round'>) => {
      const address = page(round);
      void navigate(`${address}${address.includes('?') ? '&' : '?'}payment=${id}`, { state: { here: true }, replace: opened !== undefined, preventScrollReset: true });
    },
    close: () => {
      if ((location.state as { here?: boolean } | null)?.here) void navigate(-1);
      else if (opened) void navigate(page(opened.round), { replace: true, preventScrollReset: true });
    },
  };
}
