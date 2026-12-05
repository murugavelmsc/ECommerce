# Frontend

React, TypeScript, and Vite storefront and administration interface for the
ecommerce platform.

## Local development

Prerequisites: Node.js 22+ and the backend API running on `http://localhost:5150`.

```powershell
npm ci
copy .env.example .env.local
npm run dev
```

The development server uses `VITE_API_BASE_URL` from `.env.local` and defaults
to `http://localhost:5150` through the API client. Restart Vite after changing
environment variables.

```powershell
npm run lint
npm run build
npm run preview
```

For a container build, provide the public API base URL as a build argument:

```powershell
docker build --build-arg VITE_API_BASE_URL=https://api.example.com -t ecommerce-frontend .
```

## Store and admin navigation

Customer navigation keeps Home and Deals in the storefront and opens focused,
bookmarkable `#customer/<page>` routes for Wishlist, Bag, Orders, Account,
Addresses, Help, and Support. Guest checkout and guest order history remain
available; customer support tickets require a signed-in customer account.

Admin users open the Admin workspace with bookmarkable `#admin/<page>` routes
for Overview, Catalog, Inventory, Orders, Payments & returns, Notifications,
Reports, Content, Support, Pricing, and Audit & security. Use **Continue
shopping** or **Back to storefront** to return to the store.
