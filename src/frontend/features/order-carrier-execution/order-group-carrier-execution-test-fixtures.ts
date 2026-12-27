export const GROUP = "grp-249r8";
export const OCCURRENCE_A = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
export const OP_A = "op-aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";

type CapState = {
  canCreate: boolean;
  allowPackageCompletion: boolean;
  hasEditableSenderContact: boolean;
  hasEditableSenderPostal: boolean;
  blockReasonCodes: string[];
  ineligibilityReasonCode: string | null;
  executableLines: Array<{ orderLineId: string; remainingPackedQuantity: number }>;
  weightGrams: number | null;
  lengthCentimeters: number | null;
  widthCentimeters: number | null;
  heightCentimeters: number | null;
  configuredSender: {
    fullName: string | null;
    mobile: string | null;
    addressLine: string | null;
    postalCode: string | null;
  };
  latestCreateOperation: null | {
    operationId: string;
    state: string;
    packageDispatchId: string;
  };
};

type ShipRow = {
  operationId: string;
  shippingGroupId: string;
  state: string;
  canTrack: boolean;
  canCancel: boolean;
  packageDispatchId: string | null;
  providerTrackingCode: string | null;
  providerStatus: string | null;
  lastErrorCode: string | null;
};

type RequestLedger = {
  capabilities: number;
  shipmentsGet: number;
  packageCompletion: number;
  senderCompletion: number;
  create: number;
  track: number;
  cancel: number;
  bodies: unknown[];
};

function baseCapability(overrides: Partial<CapState> = {}): CapState {
  return {
    canCreate: false,
    allowPackageCompletion: true,
    hasEditableSenderContact: true,
    hasEditableSenderPostal: true,
    blockReasonCodes: ["package_incomplete"],
    ineligibilityReasonCode: "package_incomplete",
    executableLines: [{ orderLineId: "ol-1", remainingPackedQuantity: 2 }],
    weightGrams: null,
    lengthCentimeters: null,
    widthCentimeters: null,
    heightCentimeters: null,
    configuredSender: {
      fullName: null,
      mobile: null,
      addressLine: null,
      postalCode: null,
    },
    latestCreateOperation: null,
    ...overrides,
  };
}

export function capabilityDto(state: CapState) {
  return {
    shippingGroupId: GROUP,
    transportMode: "CarrierApi",
    methodLabel: "CarrierApi Tipax",
    methodCode: "tipax:carrier-standard",
    recipientName: "Buyer",
    cityName: "Tehran",
    originLocationCode: "101",
    destinationLocationCode: "201",
    declaredValue: 100000,
    canCreate: state.canCreate,
    allowPackageCompletion: state.allowPackageCompletion,
    hasEditableSenderContact: state.hasEditableSenderContact,
    hasEditableSenderPostal: state.hasEditableSenderPostal,
    blockReasonCodes: state.blockReasonCodes,
    ineligibilityReasonCode: state.ineligibilityReasonCode,
    executableLines: state.executableLines,
    weightGrams: state.weightGrams,
    lengthCentimeters: state.lengthCentimeters,
    widthCentimeters: state.widthCentimeters,
    heightCentimeters: state.heightCentimeters,
    configuredSender: state.configuredSender,
    latestCreateOperation: state.latestCreateOperation,
  };
}

export function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

export function installFetchFixture(options?: {
  onCreate?: (body: Record<string, unknown>, ledger: RequestLedger) => Response | Promise<Response>;
  onTrack?: () => Response;
  onShipmentsGet?: (ledger: RequestLedger) => Response | null;
}) {
  const ledger: RequestLedger = {
    capabilities: 0,
    shipmentsGet: 0,
    packageCompletion: 0,
    senderCompletion: 0,
    create: 0,
    track: 0,
    cancel: 0,
    bodies: [],
  };

  let cap = baseCapability();
  let ships: ShipRow[] = [];
  let createMode: "success" | "replay" | "intent_conflict" | "unknown_create" = "success";
  let allocationCount = 0;
  let providerCreates = 0;

  const original = globalThis.fetch;
  globalThis.fetch = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(typeof input === "string" || input instanceof URL ? input : input.url);
    const method = (init?.method ?? "GET").toUpperCase();

    if (url.includes("/shipments/capabilities") && method === "GET") {
      ledger.capabilities += 1;
      return jsonResponse(200, [capabilityDto(cap)]);
    }
    if (url.includes("/shipments?") && method === "GET" && !url.includes("capabilities")) {
      ledger.shipmentsGet += 1;
      const override = options?.onShipmentsGet?.(ledger);
      if (override) return override;
      return jsonResponse(200, ships);
    }
    if (url.endsWith("/shipments/package-completion") && method === "POST") {
      ledger.packageCompletion += 1;
      const body = JSON.parse(String(init?.body ?? "{}")) as Record<string, unknown>;
      ledger.bodies.push({ kind: "package-completion", body });
      cap = {
        ...cap,
        weightGrams: Number(body.weightGrams),
        lengthCentimeters: Number(body.lengthCentimeters),
        widthCentimeters: Number(body.widthCentimeters),
        heightCentimeters: Number(body.heightCentimeters),
        allowPackageCompletion: false,
        blockReasonCodes: ["sender_incomplete"],
        ineligibilityReasonCode: "sender_incomplete",
        canCreate: false,
      };
      return jsonResponse(200, {
        operationId: "pkg-complete",
        shippingGroupId: GROUP,
        state: "Succeeded",
        canTrack: false,
        canCancel: false,
        packageDispatchId: null,
      });
    }
    if (url.endsWith("/shipments/sender-completion") && method === "POST") {
      ledger.senderCompletion += 1;
      const body = JSON.parse(String(init?.body ?? "{}")) as Record<string, unknown>;
      ledger.bodies.push({ kind: "sender-completion", body });
      cap = {
        ...cap,
        configuredSender: {
          fullName: String(body.fullName ?? ""),
          mobile: String(body.mobile ?? ""),
          addressLine: String(body.addressLine ?? ""),
          postalCode: String(body.postalCode ?? ""),
        },
        hasEditableSenderContact: true,
        hasEditableSenderPostal: true,
        blockReasonCodes: [],
        ineligibilityReasonCode: null,
        canCreate: true,
        allowPackageCompletion: false,
      };
      return jsonResponse(200, {
        operationId: "sender-complete",
        shippingGroupId: GROUP,
        state: "Succeeded",
        canTrack: false,
        canCancel: false,
        packageDispatchId: null,
      });
    }
    if (url.endsWith("/shipments") && method === "POST") {
      ledger.create += 1;
      const body = JSON.parse(String(init?.body ?? "{}")) as Record<string, unknown>;
      ledger.bodies.push({ kind: "create", body });
      if (options?.onCreate) return options.onCreate(body, ledger);
      if (createMode === "intent_conflict") {
        return jsonResponse(409, { errorCode: "shipping.carrier.shipment.intent_conflict" });
      }
      if (createMode === "unknown_create") {
        return jsonResponse(409, { errorCode: "shipping.carrier.shipment.unknown" });
      }
      const occurrence =
        typeof body.packageDispatchId === "string" && body.packageDispatchId.trim().length > 0
          ? body.packageDispatchId.trim()
          : OCCURRENCE_A;
      const existing = ships.find((s) => s.packageDispatchId === occurrence);
      if (existing || createMode === "replay") {
        // same occurrence → same operation; no second allocation/provider
        const row: ShipRow = {
          ...(existing ?? {
            operationId: OP_A,
            shippingGroupId: GROUP,
            state: "Succeeded",
            canTrack: true,
            canCancel: true,
            packageDispatchId: occurrence,
            providerTrackingCode: "TRK-1",
            providerStatus: "Created",
            lastErrorCode: null,
          }),
          state: "Succeeded",
          packageDispatchId: occurrence,
        };
        ships = ships.some((s) => s.packageDispatchId === occurrence)
          ? ships.map((s) => (s.packageDispatchId === occurrence ? row : s))
          : [...ships, row];
        cap = {
          ...cap,
          canCreate: true,
          latestCreateOperation: {
            operationId: row.operationId,
            state: "Succeeded",
            packageDispatchId: occurrence,
          },
        };
        return jsonResponse(200, row);
      }
      allocationCount += 1;
      providerCreates += 1;
      const opId = `op-${occurrence}`;
      const row: ShipRow = {
        operationId: opId,
        shippingGroupId: GROUP,
        state: "Succeeded",
        canTrack: true,
        canCancel: true,
        packageDispatchId: occurrence,
        providerTrackingCode: `TRK-${allocationCount}`,
        providerStatus: "Created",
        lastErrorCode: null,
      };
      ships = [...ships, row];
      const remaining = Math.max(0, (cap.executableLines[0]?.remainingPackedQuantity ?? 1) - 1);
      cap = {
        ...cap,
        canCreate: remaining > 0,
        latestCreateOperation: {
          operationId: opId,
          state: "Succeeded",
          packageDispatchId: occurrence,
        },
        executableLines: [{ orderLineId: "ol-1", remainingPackedQuantity: remaining }],
      };
      return jsonResponse(200, row);
    }
    if (url.includes("/shipments/") && url.endsWith("/track") && method === "POST") {
      ledger.track += 1;
      if (options?.onTrack) return options.onTrack();
      return jsonResponse(409, { errorCode: "shipping.carrier.shipment.unknown" });
    }
    if (url.includes("/shipments/") && url.endsWith("/cancel") && method === "POST") {
      ledger.cancel += 1;
      return jsonResponse(200, ships[0] ?? {});
    }
    return jsonResponse(404, { errorCode: "not_found" });
  }) as typeof fetch;

  return {
    ledger,
    get allocationCount() {
      return allocationCount;
    },
    get providerCreates() {
      return providerCreates;
    },
    get ships() {
      return ships;
    },
    applyServerAcceptedCreate(occurrence: string) {
      allocationCount += 1;
      providerCreates += 1;
      const opId = `op-${occurrence}`;
      const row: ShipRow = {
        operationId: opId,
        shippingGroupId: GROUP,
        state: "Succeeded",
        canTrack: true,
        canCancel: true,
        packageDispatchId: occurrence,
        providerTrackingCode: `TRK-${allocationCount}`,
        providerStatus: "Created",
        lastErrorCode: null,
      };
      ships = [...ships, row];
      const remaining = Math.max(0, (cap.executableLines[0]?.remainingPackedQuantity ?? 1) - 1);
      cap = {
        ...cap,
        canCreate: remaining > 0,
        latestCreateOperation: {
          operationId: opId,
          state: "Succeeded",
          packageDispatchId: occurrence,
        },
        executableLines: [{ orderLineId: "ol-1", remainingPackedQuantity: remaining }],
      };
      return row;
    },
    setCreateMode(mode: typeof createMode) {
      createMode = mode;
    },
    setCapability(next: CapState) {
      cap = next;
    },
    setShipments(next: ShipRow[]) {
      ships = next;
    },
    restore() {
      globalThis.fetch = original;
    },
  };
}

export function readyCapability(overrides: Partial<CapState> = {}): CapState {
  return baseCapability({
    canCreate: true,
    allowPackageCompletion: false,
    blockReasonCodes: [],
    ineligibilityReasonCode: null,
    weightGrams: 500,
    lengthCentimeters: 20,
    widthCentimeters: 15,
    heightCentimeters: 10,
    configuredSender: {
      fullName: "Store",
      mobile: "09120000000",
      addressLine: "Addr",
      postalCode: "1111111111",
    },
    ...overrides,
  });
}
