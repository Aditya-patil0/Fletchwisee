FROM node:20-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
# Vite puts these into the page at build time, so a change needs a new build. They are not secrets.
ARG VITE_GOOGLE_CLIENT_ID
ENV VITE_GOOGLE_CLIENT_ID=$VITE_GOOGLE_CLIENT_ID
ARG VITE_RESUME_ENABLED
ENV VITE_RESUME_ENABLED=$VITE_RESUME_ENABLED
ARG VITE_BRANDFETCH_CLIENT_ID
ENV VITE_BRANDFETCH_CLIENT_ID=$VITE_BRANDFETCH_CLIENT_ID
# The business shown on the policy and contact pages (lib/business.ts).
ARG VITE_BUSINESS_NAME
ENV VITE_BUSINESS_NAME=$VITE_BUSINESS_NAME
ARG VITE_BUSINESS_EMAIL
ENV VITE_BUSINESS_EMAIL=$VITE_BUSINESS_EMAIL
ARG VITE_BUSINESS_PHONE
ENV VITE_BUSINESS_PHONE=$VITE_BUSINESS_PHONE
ARG VITE_BUSINESS_ADDRESS
ENV VITE_BUSINESS_ADDRESS=$VITE_BUSINESS_ADDRESS
# Hosted payment pages of the paid plans (lib/paymentLinks.ts). Public addresses.
ARG VITE_PAYMENT_LINK_PRO
ENV VITE_PAYMENT_LINK_PRO=$VITE_PAYMENT_LINK_PRO
ARG VITE_PAYMENT_LINK_PREMIUM
ENV VITE_PAYMENT_LINK_PREMIUM=$VITE_PAYMENT_LINK_PREMIUM
RUN npm run build

FROM nginx:alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY security-headers.conf /etc/nginx/snippets/security-headers.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
