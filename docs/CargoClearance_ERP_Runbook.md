# CargoClear ERP Module — Implementation Runbook (`Sheikh-Travel-System`)

Branch: `feat/cargo-clearance-module`
Module Code: `CARGO_CLEARANCE` (Legacy key: `cargo-clearance`, opt-in per tenant)

## 1. SQL Server Migration Order
Execute these scripts in order on `SheikhTravelSystemDB` (or let `DatabaseMigrationRegistry` apply them):
1. `Backend/Database/CargoClearance_Phase1.sql` (`Cargo.Importers`, `Cargo.Shipments`, `Cargo.CargoPackages`, `Cargo.ShipmentTracking`, `Cargo.ShipmentDocuments`, `Cargo.FollowUpTasks`, `Cargo.Invoices`)
2. `Backend/Database/CargoClearance_Phase2.sql` (`Customs.Declarations`, `Customs.DeclarationItems`, `Customs.Assessments`, `Customs.AssessmentLines`, `Customs.Payments`, `Customs.Examinations`, `Customs.Queries`, `Customs.Releases`)
3. `Backend/Database/CargoClearance_Phase3.sql` (`Cargo.InvoiceLines`, `Cargo.CustomerPayments`, `Cargo.Partners`, `Cargo.ShipmentCharges`, `Cargo.Deliveries`)
4. `Backend/Database/CargoClearance_Phase5.sql` (`Cargo.PswAuthorizations`, `Cargo.NotificationRules`)
5. `Backend/Database/CargoClearance_Phase6.sql` (`Cargo.VendorBills`, `Cargo.VendorPayments`, `Cargo.DemurrageRecords`, `Cargo.DocumentOcrResults`)
6. `Backend/Database/CargoClearance_Phase7.sql` (`Cargo.WarehouseReceipts`)
7. `Backend/Database/CargoClearance_Phase8.sql` (`Cargo.ExchangeRates`, `Cargo.ChargeCategories`)

## 2. Permissions (`CargoClearancePermissions`)
- `Cargo.View` — View shipments, importers, documents, tracking, reports
- `Cargo.Manage` — Create/update importers, bookings, tracking, follow-ups, deliveries, demurrage, warehouse
- `Cargo.Documents.Manage` — Upload, verify/reject documents, OCR extraction/verification
- `Cargo.Customs.Manage` — File GD/SD, assessments, examinations, queries, releases, PSW authorizations
- `Cargo.Finance.View` — View cargo invoices, profitability, outstanding, vendor bills
- `Cargo.Finance.Manage` — Create invoices, record customer/duty/vendor payments, shipment charges
- `Cargo.Pii.View` — View unmasked importer CNIC

## 3. API Endpoints (`/api/cargo-clearance/*`)
- **Core**: `GET dashboard/summary`, `CRUD importers`, `GET/POST shipments`, `POST shipments/{id}/tracking`, `GET/POST/PATCH follow-ups`
- **Customs & Docs**: `GET shipments/{id}/customs`, `POST customs/declarations`, `POST customs/assessments`, `POST customs/payments`, `POST customs/examinations`, `POST/PATCH customs/queries`, `POST customs/releases`, `POST/PATCH documents`
- **Finance & Delivery**: `GET/POST shipments/{id}/invoices`, `POST payments`, `GET shipments/{id}/profitability`, `POST charges`, `GET/POST partners`, `GET/POST deliveries`, `POST deliveries/{id}/complete`
- **Reports, PSW & Notifications**: `GET reports/shipment-register`, `GET reports/outstanding`, `GET reports/revenue-summary`, `GET/POST psw-authorizations`, `GET/POST notification-rules`, `POST notifications/send`
- **Settlements, Demurrage & OCR**: `GET/POST vendor-bills`, `POST vendor-payments`, `GET/POST demurrage`, `GET/POST documents/{id}/ocr`, `POST documents/ocr/{id}/verify`
- **Warehouse & Portal**: `GET/POST warehouse`, `POST warehouse/{id}/handover`, `GET portal/track/{shipmentNo}`

## 4. Verification Commands
- **Backend (.NET 8)**:
  `dotnet test SheikhTravelSystem.slnx --no-restore --disable-build-servers -p:UseSharedCompilation=false -m:1 --filter "FullyQualifiedName~CargoClearance"`
- **Angular ERP (`Frontend/sheikhgo-erp`)**:
  `npx tsc --noEmit`
- **Flutter Mobile (`Frontend/sheikh-driver`)**:
  `flutter analyze lib/features/cargo_clearance test/features/cargo_clearance`
  `flutter test test/features/cargo_clearance/cargo_clearance_test.dart`
