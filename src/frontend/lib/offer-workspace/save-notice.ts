import { toast } from "react-toastify";
import type { OfferWorkspaceMessages } from "./messages";

/** Emit once at the completed save boundary, with the existing application ToastContainer. */
export function showOfferSaveNotice(message: string | null, t: OfferWorkspaceMessages) {
  if (!message) return;
  const options = { autoClose: 3000, pauseOnHover: false, pauseOnFocusLoss: false, closeOnClick: true };
  if (message === t.partialSaved) toast.warning(message, options);
  else if (message === t.noChanges || message === t.reloaded || message === t.draftRestored) toast.info(message, options);
  else toast.success(message, options);
}
