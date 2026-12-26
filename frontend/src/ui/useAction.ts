import { useMutation, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../api/client';
import { codeText, useI18n } from '../i18n';
import { useToast } from './Notices';

/** Which input a refusal is about, for rules that are only checked on the server. */
const inputFor: Record<string, string> = {
  'phone.invalid': 'phone',
  'account.phone_taken': 'phone',
  'account.email_taken': 'email',
  'account.wrong_password': 'current',
  'payment.future_date': 'paidOn',
  'payment.method_invalid': 'method',
  'payment.proof_required': 'file',
  'payment.reason_required': 'reason',
  'file.type': 'file',
  'file.too_large': 'file',
  'committee.date_out_of_range': 'firstDueDate',
};

interface Options<TResult> {
  /** Said once it worked. */
  done?: string | ((result: TResult) => string);
  onDone?: (result: TResult) => void;
  /** A form shows its own errors next to the inputs. Anything else gets a short notice. */
  form?: boolean;
}

/** Runs one change on the server, then refreshes whatever is on screen. */
export function useAction<TInput = void, TResult = unknown>(run: (input: TInput) => Promise<TResult>, { done, onDone, form }: Options<TResult> = {}) {
  const client = useQueryClient();
  const toast = useToast();
  const { t, explain } = useI18n();
  const refresh = () => client.invalidateQueries({ predicate: ({ queryKey: [kind] }) => kind !== 'proof' && kind !== 'about' });

  const mutation = useMutation({
    mutationFn: run,
    onSuccess: async (result) => {
      await refresh();
      if (done) toast(typeof done === 'function' ? done(result) : done);
      onDone?.(result);
    },
    onError: (error) => {
      if (!form) toast(explain(error), 'error');
      // Somebody else was faster, so what is on screen is out of date.
      if (error instanceof ApiError && (error.status === 409 || error.status === 404)) void refresh();
    },
  });

  const error = mutation.error instanceof ApiError ? mutation.error : null;
  return {
    run: mutation.mutate,
    busy: mutation.isPending,
    failed: mutation.error,
    reset: mutation.reset,
    /** The message for one input, if the refusal is about it. */
    errorFor: (input: string) => {
      const code = error?.fields[input] ?? (error && inputFor[error.code] === input ? error.code : undefined);
      return code ? codeText(t, code) : null;
    },
    /** The message for the form as a whole. */
    message: mutation.error && !(error && inputFor[error.code]) ? explain(mutation.error) : null,
  };
}

/** What to say about a missing choice or file. Anything else is text to fill in. */
const whenMissing: Record<string, string> = { method: 'payment.method_invalid', file: 'payment.proof_required', who: 'member.who_required' };

/** Reports empty inputs, and any others the page can already tell are wrong, without a round trip. */
export function requireFilled(values: Record<string, string>, wrong: Record<string, string | false> = {}) {
  const missing = Object.entries(values).filter(([, value]) => value.trim() === '').map(([name]) => [name, whenMissing[name] ?? 'required'] as const);
  const fields = Object.fromEntries([...Object.entries(wrong).filter((entry): entry is [string, string] => entry[1] !== false), ...missing]);
  if (Object.keys(fields).length > 0) throw new ApiError(400, 'invalid', fields);
}
