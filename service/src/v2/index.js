// REST unter /v2. Token im Header "Authorization: Bearer <token>". Fehler: { "error": { "code": "...", "message": "..." } }
// – der Launcher zeigt den Text zu "service.<code>" an. Die Mod fragt nur öffentliche Routen ab (/v2/players, Bilder).

import { authenticateV2, requireRoleV2 } from "../auth.js";
import { MAX_FORM_BYTES, MAX_JSON_BYTES, MAX_PLAYERS_BYTES } from "../constants.js";
import { json, need, readForm, readJson } from "../http.js";
import { limitByAddress, limitByUser } from "../limits.js";
import { capeImage } from "../shared.js";
import { v2DeleteMe, v2Devices, v2Me, v2Register, v2RemoveDevice, v2RemoveOtherDevices, v2SignOut } from "./account.js";
import { v2AddAdmin, v2AdminLog, v2Admins, v2Ban, v2Bans, v2CloseReport, v2RemoveAdmin, v2Report, v2Reports, v2Unban } from "./admin.js";
import { v2Capes, v2DeleteCustom, v2DeleteOfficial, v2Review, v2SetActiveCape, v2SubmissionImage, v2Submissions, v2Submit, v2UploadOfficial,
  v2Withdraw } from "./capes.js";
import { v2Chat, v2ChatRead, v2ChatSend, v2PartyChat, v2PartyChatRead, v2PartyChatSend } from "./chat.js";
import { v2Accept, v2Block, v2Blocks, v2Decline, v2FriendProfile, v2ReadNotifications, v2Request, v2Unblock, v2Unfriend } from "./friends.js";
import { v2InboxDelete, v2InboxGet, v2InboxSend, v2InviteWithdraw } from "./inbox.js";
import { v2GetKeys, v2PartyKeys, v2PutKeys } from "./keys.js";
import { v2DeleteName, v2Names, v2ResolveName, v2SetName } from "./names.js";
import { v2CreatePack, v2DeletePack, v2GetPack, v2InvitePack, v2Packs, v2PackInstalled, v2RemovePackMember, v2SubscribePack,
  v2UpdatePack } from "./packs.js";
import { v2CreateParty, v2DeclineParty, v2InviteParty, v2JoinParty, v2KickParty, v2LeaveParty, v2MoveParty } from "./party.js";
import { v2Live, v2Players, v2Push } from "./players.js";
import { v2Remote, v2Tunnel } from "./remote.js";
import { v2ReleasePromote, v2ReleasePublish, v2ReleaseState } from "./release.js";
import { v2Status, v2Sync } from "./sync.js";
import { v2TotpEnd, v2TotpReset, v2TotpSetup, v2TotpStatus, v2TotpVerify } from "./totp.js";

const ID = "([0-9a-f]{32})";
const path = pattern => new RegExp("^/v2" + pattern.replaceAll(":id", ID) + "$");

// [Methode, Pfad (Gruppen = Parameter), Zugriff, Handler, Limit]
// Zugriff: "public", "user", "admin-setup" (Rolle Admin, ohne Zwei-Faktor), "admin" und "owner" (mit Zwei-Faktor)
const ROUTES = [
  ["GET", path("/?"), "public", () => json({ ok: true, service: "axoclient", api: 2 })],
  ["GET", path("/health"), "public", health],

  ["POST", path("/auth/register"), "public", v2Register, "REGISTER"],
  ["DELETE", path("/auth/token"), "user", v2SignOut],

  ["GET", path("/me"), "user", v2Me],
  ["DELETE", path("/me"), "user", v2DeleteMe],
  ["GET", path("/devices"), "user", v2Devices],
  ["DELETE", path("/devices"), "user", v2RemoveOtherDevices],
  ["DELETE", path("/devices/:id"), "user", v2RemoveDevice],
  ["GET", path("/sync"), "user", v2Sync],
  ["POST", path("/sync"), "user", v2Sync],
  ["PUT", path("/status"), "user", v2Status],
  ["GET", path("/push"), "user", v2Push],

  ["PUT", path("/keys"), "user", v2PutKeys],
  ["GET", path("/keys/:id"), "user", v2GetKeys],
  ["GET", path("/party/keys"), "user", v2PartyKeys],

  ["POST", path("/friends/requests"), "user", v2Request, "SEND"],
  ["DELETE", path("/friends/requests/:id"), "user", v2Decline],
  ["GET", path("/friends/:id/profile"), "user", v2FriendProfile],
  ["POST", path("/friends/:id"), "user", v2Accept],
  ["DELETE", path("/friends/:id"), "user", v2Unfriend],
  ["GET", path("/blocks"), "user", v2Blocks],
  ["POST", path("/blocks/:id"), "user", v2Block],
  ["DELETE", path("/blocks/:id"), "user", v2Unblock],
  ["POST", path("/reports"), "user", v2Report, "SEND"],
  ["POST", path("/notifications/read"), "user", v2ReadNotifications],

  ["GET", path("/chat/:id"), "user", v2Chat],
  ["POST", path("/chat/:id"), "user", v2ChatSend, "SEND"],
  ["POST", path("/chat/:id/read"), "user", v2ChatRead],

  ["POST", path("/party"), "user", v2CreateParty],
  ["DELETE", path("/party"), "user", v2LeaveParty],
  ["POST", path("/party/invites"), "user", v2InviteParty, "SEND"],
  ["POST", path("/party/move"), "user", v2MoveParty, "SEND"],
  ["GET", path("/party/chat"), "user", v2PartyChat],
  ["POST", path("/party/chat"), "user", v2PartyChatSend, "SEND"],
  ["POST", path("/party/chat/read"), "user", v2PartyChatRead],
  ["DELETE", path("/party/members/:id"), "user", v2KickParty],
  ["POST", path("/party/:id/join"), "user", v2JoinParty],
  ["DELETE", path("/party/invites/:id"), "user", v2DeclineParty],

  ["GET", path("/packs"), "user", v2Packs],
  ["POST", path("/packs"), "user", v2CreatePack, "SEND"],
  ["GET", path("/packs/:id"), "user", v2GetPack],
  ["PUT", path("/packs/:id"), "user", v2UpdatePack, "SEND"],
  ["DELETE", path("/packs/:id"), "user", v2DeletePack],
  ["POST", path("/packs/:id/members"), "user", v2InvitePack, "SEND"],
  ["DELETE", path("/packs/:id/members/:id"), "user", v2RemovePackMember],
  ["POST", path("/packs/:id/subscribe"), "user", v2SubscribePack],
  ["PUT", path("/packs/:id/installed"), "user", v2PackInstalled],

  ["POST", path("/inbox"), "user", v2InboxSend, "SEND"],
  ["GET", path("/inbox/:id"), "user", v2InboxGet],
  ["DELETE", path("/inbox/:id"), "user", v2InboxDelete],
  ["DELETE", path("/invites/:id"), "user", v2InviteWithdraw],

  ["GET", path("/names"), "user", v2Names],
  ["GET", path("/names/([a-z0-9-]{3,24})"), "user", v2ResolveName],
  ["PUT", path("/names/([A-Za-z0-9._-]{1,120})"), "user", v2SetName, "SEND"],
  ["DELETE", path("/names/([A-Za-z0-9._-]{1,120})"), "user", v2DeleteName, "SEND"],

  ["GET", path("/capes"), "public", v2Capes],
  ["GET", path("/capes/([a-z0-9_-]{1,32})\\.png"), "public", capeImage],
  ["PUT", path("/capes/active"), "user", v2SetActiveCape],
  ["POST", path("/capes/submissions"), "user", v2Submit, "SEND"],
  ["DELETE", path("/capes/submissions"), "user", v2Withdraw],
  ["DELETE", path("/capes/custom/([a-z0-9_-]{1,64})"), "user", v2DeleteCustom],
  ["GET", path("/submissions/:id\\.png"), "public", v2SubmissionImage],

  ["GET", path("/admin/totp"), "admin-setup", v2TotpStatus],
  ["POST", path("/admin/totp"), "admin-setup", v2TotpSetup],
  ["POST", path("/admin/totp/verify"), "admin-setup", v2TotpVerify],
  ["DELETE", path("/admin/totp/session"), "admin-setup", v2TotpEnd],
  ["DELETE", path("/admin/totp/:id"), "owner", v2TotpReset],

  ["GET", path("/admin/submissions"), "admin", v2Submissions],
  ["POST", path("/admin/submissions/:id"), "admin", v2Review],
  ["POST", path("/admin/capes"), "admin", v2UploadOfficial],
  ["DELETE", path("/admin/capes/([a-z0-9_-]{1,32})"), "admin", v2DeleteOfficial],
  ["GET", path("/admin/reports"), "admin", v2Reports],
  ["DELETE", path("/admin/reports/:id"), "admin", v2CloseReport],
  ["GET", path("/admin/bans"), "admin", v2Bans],
  ["PUT", path("/admin/bans/:id"), "admin", v2Ban],
  ["DELETE", path("/admin/bans/:id"), "admin", v2Unban],
  ["GET", path("/admin/log"), "owner", v2AdminLog],
  ["GET", path("/admin/release"), "owner", v2ReleaseState],
  ["POST", path("/admin/release"), "owner", v2ReleasePublish],
  ["POST", path("/admin/release/promote"), "owner", v2ReleasePromote],
  ["GET", path("/admin/admins"), "owner", v2Admins],
  ["PUT", path("/admin/admins/:id"), "owner", v2AddAdmin],
  ["DELETE", path("/admin/admins/:id"), "owner", v2RemoveAdmin],

  ["POST", path("/players"), "public", v2Players, "PUBLIC"],
  ["GET", path("/live"), "user", v2Live],
  // Prüft den Zugriff selbst: das Server-Programm hat kein Konto, sondern den Schlüssel seines Raums
  ["GET", path("/remote/([0-9a-f]{64})"), "public", v2Remote, "PUBLIC"],
  ["GET", path("/tunnel/:id"), "public", v2Tunnel, "PUBLIC"]
];

async function health({ db }) {
  await db.prepare("SELECT 1").first();
  return json({ ok: true });
}

export async function handleV2(request, env, execution) {
  const url = new URL(request.url);
  let route = null;
  let params = [];
  let pathKnown = false;
  for (const candidate of ROUTES) {
    const match = url.pathname.match(candidate[1]);
    if (!match)
      continue;
    pathKnown = true;
    if (candidate[0] === request.method) {
      route = candidate;
      params = match.slice(1);
      break;
    }
  }
  need(route, pathKnown ? 405 : 404, pathKnown ? "method_not_allowed" : "not_found");
  checkLauncherVersion(request, env);

  const [, , access, handler, limit] = route;
  const context = { env, execution, db: env.DB, request, url, body: {}, form: null, me: null, device: null, elevated: 0 };

  // Erst prüfen, wer fragt und wie oft, dann den Body lesen
  if (access === "public") {
    if (limit)
      await limitByAddress(env, request, limit);
  } else {
    const { uuid, device, elevated } = await authenticateV2(context.db, request);
    context.me = uuid;
    context.device = device;
    context.elevated = elevated;
    await limitByUser(env, uuid, "USER");
    if (limit)
      await limitByUser(env, uuid, limit);
    if (access !== "user")
      await requireRoleV2(context, access);
  }
  if (request.method === "POST" || request.method === "PUT") {
    const type = request.headers.get("Content-Type") ?? "";
    if (type.startsWith("multipart/form-data"))
      context.form = await readForm(request, MAX_FORM_BYTES);
    else
      context.body = await readJson(request, access === "public" ? MAX_PLAYERS_BYTES : MAX_JSON_BYTES);
  }
  return handler(context, ...params);
}

/** Optional: zu alte Launcher (Header X-AxoClient-Version) bekommen "update_required". */
function checkLauncherVersion(request, env) {
  const min = env.MIN_LAUNCHER;
  const version = request.headers.get("X-AxoClient-Version");
  if (!min || !version)
    return;
  const parts = value => value.split(/[.+-]/).slice(0, 3).map(part => parseInt(part, 10) || 0);
  const [actual, wanted] = [parts(version), parts(min)];
  for (let i = 0; i < 3; i++) {
    if (actual[i] > wanted[i])
      return;
    need(actual[i] === wanted[i], 426, "update_required", "Bitte aktualisiere AxoClient.");
  }
}
