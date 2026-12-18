# Stripe hand-off

Checkout and orders already work. The only missing part is the real payment.
Where the payment goes, there's a "Payment coming soon" area. You replace it with Stripe and call **one method** when Stripe confirms the payment.

## 1. What an order looks like

Orders are stored in Firebase at `orders/{orderId}`. The Android app reads the same node.

| Field | What it is |
|---|---|
| `orderId` | Whole number (1, 2, 3...). The key is the same number as text. |
| `buyerId`, `buyerEmail` | Who placed the order. |
| `status` | `PendingPayment` → `Paid` → `Delivered`. It can also be `Cancelled`, or `PaymentProblem` (refund needed). |
| `createdAt`, `expiresAt` | Unix milliseconds. The buyer has **15 minutes** to pay (`OrderService.PaymentTime`). |
| `total` | **The amount to charge**, 2 decimals, in `currency`. |
| `currency` | **The currency to charge in**: `CAD`, `USD`, `MXN`, `BRL` or `EUR`. |
| `totalCad`, `exchangeRate` | The same total in CAD, and the rate fixed at checkout (for reference). |
| `paidAt`, `paymentId` | Filled in by `MarkPaidAsync`. Put the Stripe PaymentIntent id in `paymentId`. |
| `characters`, `items` | Which character receives which item (used for delivery). |

The server computes the totals from the item prices in Firebase. **Never take an amount from the browser or the phone.** Always read `order.Total` and `order.Currency` on the server.

## 2. Where the payment area is

- Website: **`Views/Orders/Details.cshtml`** (`/Orders/{id}`). Look for the block that starts with `PAYMENT AREA` and its `STRIPE:` comment.
  - It's shown only while the order is `PendingPayment`.
  - Replace the "Payment coming soon" text and the **Simulate payment (test)** button with the Stripe Payment Element.
- The countdown and the Cancel button are just outside that block, so leave them alone.

## 3. What to build

1. **Create the PaymentIntent on the server.** For example, add `POST /Orders/{id}/payment-intent` in `OrdersController`. In it:
   - Load the order with `OrderRepository.GetAsync(id)`.
   - Check that it belongs to the signed-in buyer (`order.BuyerId == _user.Uid`). Copy the check in `LoadOwnAsync`.
   - Check that it's still `PendingPayment` and not past `expiresAt`.
   - Create the PaymentIntent for **`order.Total` in `order.Currency`**. Stripe wants the smallest unit, so cents: `(long)Math.Round(order.Total * 100)`, with the currency in lower case.
   - Put `orderId` in the PaymentIntent's `metadata`, so the webhook knows which order it is.
   - Send only the `client_secret` back to the page.
2. **Show the Payment Element** in the payment area, using that `client_secret`.
3. **Mark the order paid ONLY after Stripe confirms.** Do it from the Stripe **webhook** (`payment_intent.succeeded`), not from the browser's "success" redirect, because someone can fake the redirect.

   ```csharp
   // In the webhook, after checking Stripe's signature:
   int orderId = int.Parse(paymentIntent.Metadata["orderId"]);
   RepoResult result = await _orderService.MarkPaidAsync(orderId, paymentIntent.Id);
   ```

   `MarkPaidAsync` (in `Services/Data/OrderService.cs`) does the rest:
   - items go `In_Cart` → `Sold`
   - the order goes to `Paid` with `paidAt` and `paymentId`
   - the items leave the buyer's cart
   - every admin gets a "New sale #{id}" email

   It's safe if Stripe calls the webhook twice with the same PaymentIntent. If the payment arrives too late, for a cancelled order, or when an item is no longer reserved, the order becomes **`PaymentProblem`**. It then shows in red on the admin Deliveries page under "Needs refund", so refund it in Stripe.
4. **Remove the test code** once Stripe works:
   - `OrdersController.SimulatePayment` and the button in `Details.cshtml`
   - `POST /api/orders/{id}/simulate-payment` in `Controllers/Api/OrdersApiController.cs`

   They only work in Development, but it's cleaner to remove them.

Keep the Stripe secret key and the webhook signing secret in `dotnet user-secrets`, like the Firebase and email secrets. Never put them in `appsettings.json`.

## 4. Android

The Android app has no order screen yet. It has `models/Order.java` only.
- Its checkout should call `POST /api/orders/checkout` with the Firebase ID token. The body is `{ itemKeys, characters, currency }`, and the reply is the order.
- When the order screen (`OrderActivity`) is built, its **Pay area** is the part to make real:
  1. Call a **new server endpoint that you create**, for example `POST /api/orders/{id}/payment-intent`. It works like step 3.1, but sits in `OrdersApiController` with `[Authorize(Roles = Roles.Buyer)]` and reads the uid from the token.
  2. Show Stripe's Android **PaymentSheet** with the `client_secret` it returns.
  3. Do **not** mark anything paid from the phone. The same webhook calls `MarkPaidAsync`, and the app just reads `orders/{id}/status` until it says `Paid`.
- Until then, testers can use `POST /api/orders/{id}/simulate-payment`. It works only while the server runs in Development.

## 5. What else exists (so you don't rebuild it)

- `OrderService.CheckoutAsync`:
  - checks the items are Available
  - checks one character per server with TibiaData
  - reserves each item (`reservedBy`, `orderId`) and creates the `PendingPayment` order
- `OrderService.CancelAsync`: the buyer cancels, and the items go back to Available.
- `OrderExpiryService`: every minute, cancels unpaid orders past `expiresAt`.
- `OrderService.MarkDeliveredAsync`: the admin's "Mark delivered" button on `/Admin/Deliveries`.
