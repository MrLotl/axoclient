import { t } from '../i18n';

// Adressen aus Einladungen über AxoClient sind lang und geheim: angezeigt wird nur, worum es geht.
export const isInviteAddress = (address: string): boolean => address.includes('.link.axoclient.app');

export const shownAddress = (address: string): string => (isInviteAddress(address) ? t('tunnel.server') : address);
