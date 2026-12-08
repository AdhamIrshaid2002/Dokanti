# تصميم قاعدة بيانات دكانتي – المرحلة القادمة
التخزين الفعلي للنسخة الحالية: IndexedDB (data/state)، وتتضمن الحالة branches, products, sales, purchases, contacts, debts, expenses, cash, moves, returns. التصميم التالي مقترح للانتقال إلى EF Core وSQL Server؛ لم يُطبق بعد.

| الجدول | المفاتيح والعناصر الأساسية |
|---|---|
| Tenants | Id GUID, Name, IsActive |
| Branches | Id, TenantId, Name |
| ApplicationUsers | ASP.NET Identity |
| TenantUsers, BranchUsers | TenantId/UserId, BranchId/UserId, Role |
| Products | Id, TenantId, BranchId, Name, Barcode, Unit, Cost decimal(19,4), Price decimal(19,2) |
| StockBalances | TenantId, BranchId, ProductId, Quantity decimal(19,3), AverageCost decimal(19,4), RowVersion |
| StockMovements | Id, TenantId, BranchId, ProductId, QuantityDelta, SourceId, CreatedAt |
| Sales | Id, TenantId, BranchId, CustomerId nullable, Total, CostTotal, CreatedAt |
| SaleItems | Id, TenantId, SaleId, ProductId, Quantity, Price, CostSnapshot |
| SalePayments | Id, TenantId, SaleId, Amount, Method, CreatedAt |
| Purchases / PurchaseItems / PurchasePayments | مثل المبيعات مع SupplierId وتكلفة الشراء |
| Contacts | Id, TenantId, BranchId, Name, Kind, Phone |
| DebtTransactions | Id, TenantId, BranchId, ContactId, AmountSigned, SourceId, CreatedAt |
| Expenses | Id, TenantId, BranchId, Name, Amount, CreatedAt |
| CashTransactions | Id, TenantId, BranchId, AmountSigned, SourceId, Note, CreatedAt |
| Returns / ReturnItems | Id, TenantId, BranchId, OriginalSaleId, Amount, Cost, Quantity, CreatedAt |
| Devices | Id, TenantId, BranchId, RegistrationState |
| SyncOperations | TenantId, DeviceId, OperationId (unique), Type, Payload, Status, CreatedAt |
| Subscriptions | Id, TenantId, StartsAt, EndsAt, State |

## قواعد التطبيق السحابي
- كل الاستعلامات وفق TenantId المستمد من الهوية الموثقة على الخادم، لا من مدخلات العميل وحدها. استخدام مفاتيح خارجية مركبة لمنع الربط بين مؤسسات مختلفة والتحقق من صلاحية الفرع.
- كل عملية بيع تنفذ ضمن transaction واحدة: الفاتورة، تفاصيلها، الدفعات، المخزون، الدين والصندوق. حفظ تكلفة البيع التاريخية.
- المبلغ decimal لا float؛ وضع سياسة تقريب موحدة. استخدام GUID لإنشاء معرفات العمليات دون اتصال.
- منع تكرار العمليات عبر مفتاح فريد (TenantId, DeviceId, OperationId). تصميم Outbox محلي متين وإقرار من الخادم؛ معالجة تضارب الكميات والأسعار والمرتجعات دون استبدال شامل للحالة. لا يمكن ضمان المخزون اللحظي عند انقطاع عدة أجهزة مستقلة.
- توفير سجل تدقيق ونسخ احتياطي واستعادة مجربة قبل الاستخدام التجاري. عدم حذف الفواتير المعتمدة، بل تصحيحها بحركات عكسية.
